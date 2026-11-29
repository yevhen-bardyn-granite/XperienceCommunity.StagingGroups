import { Button, ButtonColor, ButtonSize, LinkButton } from '@kentico/xperience-admin-components';
import React, { useEffect, useRef } from 'react';
import { createRoot } from 'react-dom/client';

interface ReminderState {
  userId: number;
  groupId: number | null;
  groupName: string | null;
  contentHubPath: string;
  manageUrl: string;
}

const HOST_ID = 'site-staging-group-reminder';
const DISMISSAL_KEY = 'site-staging-group-reminder-dismissed';
const NOTICE_SHADOW = '0 2px 8px rgb(38 38 38 / 12%)';
const PULSE_INTERVAL_MS = 3000;
const PULSE_COUNT = 10;

interface StagingGroupReminderProps {
  groupName: string;
  manageUrl: string;
  pulseStartedAt: number;
  dismiss: () => void;
}

const StagingGroupReminder = ({ groupName, manageUrl, pulseStartedAt, dismiss }: StagingGroupReminderProps) => {
  const notice = useRef<HTMLElement>(null);

  useEffect(() => {
    const reducedMotion = window.matchMedia('(prefers-reduced-motion: reduce)');
    const elapsed = performance.now() - pulseStartedAt;
    if (reducedMotion.matches || elapsed >= PULSE_INTERVAL_MS * PULSE_COUNT) return;

    const pulseColor = 'color-mix(in srgb, var(--color-product, #4b2c82) 40%, transparent)';
    const animation = notice.current?.animate?.([
      { offset: 0, boxShadow: NOTICE_SHADOW },
      { offset: 0.65, boxShadow: NOTICE_SHADOW },
      { offset: 0.78, boxShadow: `${NOTICE_SHADOW}, 0 0 0 3px ${pulseColor}` },
      { offset: 1, boxShadow: `${NOTICE_SHADOW}, 0 0 0 8px transparent` },
    ], { duration: PULSE_INTERVAL_MS, iterations: PULSE_COUNT });
    if (!animation) return;
    animation.currentTime = elapsed;

    const stopForReducedMotion = (event: MediaQueryListEvent) => {
      if (event.matches) animation.cancel();
    };
    reducedMotion.addEventListener('change', stopForReducedMotion);
    return () => {
      reducedMotion.removeEventListener('change', stopForReducedMotion);
      animation.cancel();
    };
  }, [pulseStartedAt]);

  return (
    <aside ref={notice} aria-label="Staging group notice" style={{
      position: 'fixed', bottom: 16, right: 16, zIndex: 1000,
      display: 'flex', alignItems: 'center', gap: 8,
      maxWidth: 'min(460px, calc(100% - 32px))', boxSizing: 'border-box', padding: '6px 6px 6px 12px',
      backgroundColor: 'var(--color-paper-background, #fff)',
      color: 'var(--color-text-default-on-light, #262626)',
      border: '1px solid var(--color-border-default, #dedce1)', borderRadius: 8,
      boxShadow: NOTICE_SHADOW, font: '400 14px/16px "GT Walsheim", sans-serif',
    }}>
      <span title={`Current staging group - ${groupName}`} style={{
        minWidth: 0, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap',
      }}>Current staging group - {groupName}</span>
      <div style={{ display: 'flex', alignItems: 'center', flexShrink: 0, gap: 4 }}>
        <LinkButton href={manageUrl} icon="xp-cogwheel" aria-label="Manage staging groups" title="Manage staging groups"
          size={ButtonSize.XS} color={ButtonColor.Secondary} />
        <Button icon="xp-cancel" aria-label="Close staging group notice" title="Close"
          size={ButtonSize.XS} color={ButtonColor.Quinary} onClick={dismiss} />
      </div>
    </aside>
  );
};

/**
 * The admin shell loads this independently of the current native template.
 * Mount our own overlay; do not modify Kentico's breadcrumbs, forms or layout.
 */
export const installStagingGroupReminder = () => {
  // Keep the reminder out of embedded preview/builder frames and install once.
  if (window.top !== window || document.getElementById(HOST_ID)) return;
  const host = document.createElement('div');
  host.id = HOST_ID;
  document.body.append(host);
  const root = createRoot(host);
  let state: ReminderState | null = null;
  let pulse: { groupKey: string; startedAt: number } | null = null;
  let inFlight = false;
  let previousUrl = window.location.href;
  let dismissed: string | null = null;
  try { dismissed = sessionStorage.getItem(DISMISSAL_KEY); } catch { /* Storage can be unavailable. */ }

  const setDismissed = (key: string | null) => {
    dismissed = key;
    try {
      if (key === null) sessionStorage.removeItem(DISMISSAL_KEY);
      else sessionStorage.setItem(DISMISSAL_KEY, key);
    } catch { /* Keep dismissal in memory when browser storage is disabled. */ }
  };

  const isRelevantApp = () => {
    const path = window.location.pathname;
    const hub = state?.contentHubPath.replace(/\/$/, '');
    // Channel application slugs match those used by the existing tree adapter.
    return /\/webpages-\d+(?:\/|$)/.test(path)
      || !!hub && (path === hub || path.startsWith(`${hub}/`));
  };

  const render = () => {
    const activeKey = state?.groupId ? `${state.userId}:${state.groupId}` : null;
    if (!activeKey || !state?.groupName || !isRelevantApp() || dismissed === activeKey) {
      root.render(null);
      return;
    }
    if (pulse?.groupKey !== activeKey) pulse = { groupKey: activeKey, startedAt: performance.now() };
    root.render(<StagingGroupReminder groupName={state.groupName} manageUrl={state.manageUrl}
      pulseStartedAt={pulse.startedAt} dismiss={() => {
        setDismissed(activeKey);
        render();
      }} />);
  };

  const refresh = async () => {
    if (inFlight || document.visibilityState === 'hidden') return;
    inFlight = true;
    try {
      // GET is read-only, authorized with the native admin identity and never cached.
      const response = await fetch('/admin/api/site/staging-groups/reminder', {
        credentials: 'same-origin', cache: 'no-store', headers: { Accept: 'application/json' },
      });
      if (!response.ok || !response.headers.get('content-type')?.includes('application/json')) {
        state = null;
      } else {
        state = await response.json() as ReminderState;
        const activeKey = state.groupId ? `${state.userId}:${state.groupId}` : null;
        if (dismissed !== null && dismissed !== activeKey) setDismissed(null);
      }
    } catch {
      // An optional reminder must not interfere with the native editor.
      state = null;
    } finally {
      inFlight = false;
      render();
    }
  };

  // Native routing changes the DOM; observe only URL changes, not its markup.
  // This avoids patching history or depending on private Kentico router hooks.
  const observer = new MutationObserver(() => {
    if (previousUrl === window.location.href) return;
    previousUrl = window.location.href;
    root.render(null);
    void refresh();
  });
  observer.observe(document.body, { childList: true, subtree: true });
  window.addEventListener('focus', () => { void refresh(); });
  document.addEventListener('visibilitychange', () => {
    if (document.visibilityState === 'visible') void refresh();
  });
  window.setInterval(() => {
    if (isRelevantApp()) void refresh();
  }, 30000);
  void refresh();
};
