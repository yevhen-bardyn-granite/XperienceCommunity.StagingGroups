import { useEffect, useState } from 'react';
import { usePageCommand, usePageCommandProvider } from '@kentico/xperience-admin-base';
import { Button, ButtonColor, ButtonSize, Dialog, Headline, HeadlineSize } from '@kentico/xperience-admin-components';
import { Link, useNavigate } from 'react-router-dom';

interface StagingPage {
  readonly id: number;
  readonly pageGuid: string;
  readonly title: string;
  readonly channel: string;
  readonly language: string;
  readonly addedWhen: string;
  readonly editUrl: string | null;
  readonly kind: 'Page' | 'ContentItem';
}

interface StagingItemReference {
  readonly membershipId: number;
  readonly kind: StagingPage['kind'];
}

interface StagingGroupPagesProps {
  readonly groupId: number;
  readonly groupName: string;
  readonly backUrl: string;
  readonly pages: StagingPage[];
  readonly canDelete: boolean;
  readonly canSynchronize: boolean;
  readonly canResolveInterrupted: boolean;
  readonly run: GroupRun | null;
}

interface GroupRunItem {
  readonly membershipId: number;
  readonly member: { readonly kind: StagingPage['kind']; readonly guid: string; readonly language: string };
  readonly status: string;
  readonly error: string | null;
}

interface GroupRun {
  readonly runId: string;
  readonly restored: number;
  readonly total: number;
  readonly status: string;
  readonly error: string | null;
  readonly active: boolean;
  readonly needsReconciliation: boolean;
  readonly canRetryGroupRestore: boolean;
  readonly items: GroupRunItem[];
}

interface SyncCreateResult {
  readonly success: boolean;
  readonly synchronizationGuid?: string;
}

interface SyncProgress {
  readonly status: string;
  readonly title: string;
  readonly description: string;
  readonly finished: boolean;
}

export const StagingGroupPagesTemplate = ({
  groupId, groupName, backUrl, pages, canDelete, canSynchronize, canResolveInterrupted, run: initialRun,
}: StagingGroupPagesProps) => {
  const navigate = useNavigate();
  const [items, setItems] = useState(pages);
  const [pendingRemoval, setPendingRemoval] = useState<StagingPage | null>(null);
  const [removing, setRemoving] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [pendingSync, setPendingSync] = useState<StagingPage | null>(null);
  const [startingSync, setStartingSync] = useState(false);
  const [syncGuid, setSyncGuid] = useState<string | null>(null);
  const [syncProgress, setSyncProgress] = useState<SyncProgress | null>(null);
  const [syncError, setSyncError] = useState<string | null>(null);
  const [run, setRun] = useState(initialRun);
  const [confirmCloseRun, setConfirmCloseRun] = useState(false);
  const [closingRun, setClosingRun] = useState(false);
  const [retryingRestore, setRetryingRestore] = useState(false);
  const [runError, setRunError] = useState<string | null>(null);
  const { executeCommand } = usePageCommandProvider();
  const runItems = new Map(run?.items.map(item => [`${item.member.kind}-${item.membershipId}`, item]));
  const currentKeys = new Set(items.map(item => `${item.kind}-${item.id}`));
  const removedRunItems = run?.items.filter(item => !currentKeys.has(`${item.member.kind}-${item.membershipId}`)) ?? [];

  useEffect(() => {
    setRun(initialRun);
    setConfirmCloseRun(false);
    setRunError(null);
  }, [initialRun, groupId]);

  useEffect(() => {
    if (retryingRestore) return;
    let active = true;
    let timer: ReturnType<typeof setTimeout>;
    const poll = async () => {
      try {
        const result = await executeCommand<GroupRun | null, Record<string, never>>('GetGroupRun', {});
        if (active && result) {
          setRun(result);
          setRunError(null);
        }
      } catch {
        if (active) setRunError('Unable to refresh group sync progress. Trying again shortly.');
      } finally {
        if (active) timer = setTimeout(poll, run?.active ? 5000 : 30000);
      }
    };
    timer = setTimeout(poll, 5000);
    return () => { active = false; clearTimeout(timer); };
  }, [executeCommand, groupId, retryingRestore, run?.runId, run?.active]);

  const retryGroupRestore = async () => {
    if (!run?.canRetryGroupRestore || retryingRestore) return;
    setRetryingRestore(true);
    setRunError(null);
    try {
      const result = await executeCommand<GroupRun | null, { runId: string }>('RetryGroupRestore', { runId: run.runId });
      if (result) setRun(result);
      else setRunError('Unable to retry target group restoration. Refresh the group and try again.');
    } catch {
      setRunError('Unable to retry target group restoration. Refresh the group and try again.');
    } finally {
      setRetryingRestore(false);
    }
  };

  const closeInterruptedRun = async () => {
    if (!run || closingRun) return;
    setClosingRun(true);
    try {
      const result = await executeCommand<GroupRun, { runId: string }>('CloseInterruptedRun', { runId: run.runId });
      if (!result) {
        setRunError('Unable to close the interrupted run. Refresh the group and try again.');
        return;
      }
      setRun(result);
      setConfirmCloseRun(false);
    } catch {
      setRunError('Unable to close the interrupted run. Refresh the group and try again.');
    } finally {
      setClosingRun(false);
    }
  };
  const closeSync = () => {
    if (startingSync) return;
    setPendingSync(null);
    setSyncGuid(null);
    setSyncProgress(null);
    setSyncError(null);
  };
  useEffect(() => {
    setItems(pages);
    setPendingRemoval(null);
    setError(null);
    setPendingSync(null);
    setSyncGuid(null);
    setSyncProgress(null);
    setSyncError(null);
  }, [pages]);
  const { execute: syncPage } = usePageCommand<SyncCreateResult, StagingItemReference>('SyncItem', {
    after: result => {
      if (result?.success && result.synchronizationGuid) {
        setSyncGuid(result.synchronizationGuid);
      } else {
        setSyncError('Synchronization could not start. See the notification for details.');
      }
    },
  });
  useEffect(() => {
    if (!syncGuid) return;
    let active = true;
    let timer: ReturnType<typeof setTimeout> | undefined;
    const poll = async () => {
      try {
        const result = await executeCommand<SyncProgress, { synchronizationGuid: string }>('GetSyncProgress', { synchronizationGuid: syncGuid });
        if (!active) return;
        if (!result) {
          setSyncError('Unable to read synchronization progress. Closing this dialog does not cancel the transfer.');
          return;
        }
        setSyncProgress(result);
        if (!result.finished) timer = setTimeout(poll, 2000);
      } catch {
        if (active) setSyncError('Unable to read synchronization progress. Closing this dialog does not cancel the transfer.');
      }
    };
    void poll();
    return () => { active = false; if (timer) clearTimeout(timer); };
  }, [syncGuid, executeCommand]);
  const confirmSync = async () => {
    if (!pendingSync || startingSync || syncGuid) return;
    setStartingSync(true);
    setSyncError(null);
    try {
      await syncPage({ membershipId: pendingSync.id, kind: pendingSync.kind });
    } catch {
      setSyncError('Unable to start synchronization. Please try again.');
    } finally {
      setStartingSync(false);
    }
  };
  const { execute: removePage } = usePageCommand<StagingItemReference, StagingItemReference>('RemoveItem', {
    after: item => {
      if (!item) return;
      setItems(current => current.filter(page => page.id !== item.membershipId || page.kind !== item.kind));
      setPendingRemoval(null);
    },
  });
  const confirmRemoval = async () => {
    if (!pendingRemoval || removing || run?.active) return;
    setRemoving(true);
    setError(null);
    try {
      await removePage({ membershipId: pendingRemoval.id, kind: pendingRemoval.kind });
    } catch {
      setError('Unable to remove the item. Please try again.');
    } finally {
      setRemoving(false);
    }
  };

  return (
    <section className="staging-group-pages">
      <style>{`
        .staging-group-pages {
          --group-details-border: var(--color-border-default, #dedce1);
          box-sizing: border-box;
          min-width: 0;
          max-width: 100%;
          padding: clamp(12px, 2vw, 24px);
          color: var(--color-text-default-on-light, #262626);
        }
        .staging-group-pages__header, .staging-group-pages__heading { display: grid; justify-items: start; }
        .staging-group-pages__header { gap: 16px; }
        .staging-group-pages__heading { min-width: 0; gap: 4px; overflow-wrap: anywhere; }
        .staging-group-pages__heading > *, .staging-group-pages__run p { margin: 0; }
        .staging-group-pages__run {
          display: flex;
          align-items: flex-start;
          justify-content: space-between;
          flex-wrap: wrap;
          gap: 12px 20px;
          margin-top: 16px;
        }
        .staging-group-pages__run-text { display: grid; min-width: 0; gap: 4px; overflow-wrap: anywhere; }
        .staging-group-pages__run-actions { display: flex; flex-wrap: wrap; gap: 8px; }
        .staging-group-pages__empty { margin-top: 16px; }
        .staging-group-pages__table-container { overflow: auto; margin-top: 16px; }
        .staging-group-pages__table { width: 100%; border-collapse: collapse; text-align: left; }
        .staging-group-pages__table th, .staging-group-pages__table td { padding: 12px 16px; vertical-align: top; }
        .staging-group-pages__table th { white-space: nowrap; }
        .staging-group-pages__table thead, .staging-group-pages__table tbody tr:not(:last-child) {
          border-bottom: 1px solid var(--group-details-border);
        }
        .staging-group-pages__item { width: 28%; min-width: 11rem; overflow-wrap: anywhere; }
        .staging-group-pages__location { min-width: 8rem; overflow-wrap: anywhere; }
        .staging-group-pages__status { min-width: 7rem; overflow-wrap: anywhere; }
        .staging-group-pages__secondary {
          display: block;
          margin-top: 4px;
          color: var(--color-text-secondary-on-light, #5c5a60);
          overflow-wrap: anywhere;
        }
        .staging-group-pages__added { display: grid; gap: 4px; white-space: nowrap; }
        .staging-group-pages__added .staging-group-pages__secondary { margin-top: 0; }
        .staging-group-pages__action-column { width: 1%; }
        .staging-group-pages__actions { display: grid; grid-template-columns: max-content; gap: 6px; }
        .staging-group-pages__actions > button { width: 100%; justify-content: flex-start; }
      `}</style>
      <header className="staging-group-pages__header">
        <Button label="Back to staging groups" size={ButtonSize.S} color={ButtonColor.Secondary} onClick={() => navigate(backUrl)} />
        <div className="staging-group-pages__heading">
          <Headline size={HeadlineSize.L}>{groupName}</Headline>
          <p>{items.length} {items.length === 1 ? 'item' : 'items'} in this group</p>
        </div>
      </header>
      {run && (
        <div className="staging-group-pages__run">
          <div className="staging-group-pages__run-text">
            <p role="status"><strong>{run.status}</strong> · {run.restored} of {run.total} restored
              {run.error && <small className="staging-group-pages__secondary">{run.error}</small>}
            </p>
            {run.active && <p>This staging group is locked until the sync run finishes.</p>}
          </div>
          {canSynchronize && ((run.needsReconciliation && canResolveInterrupted) || run.canRetryGroupRestore) &&
            <div className="staging-group-pages__run-actions">
              {run.needsReconciliation && canResolveInterrupted &&
                <Button label="Close interrupted run" size={ButtonSize.S} color={ButtonColor.Secondary}
                  onClick={() => setConfirmCloseRun(true)} />}
              {run.canRetryGroupRestore &&
                <Button label="Retry group restoration" size={ButtonSize.S} color={ButtonColor.Secondary}
                  inProgress={retryingRestore} onClick={retryGroupRestore} />}
            </div>}
        </div>
      )}
      {runError && <p role="alert">{runError}</p>}
      {removedRunItems.length > 0 && <ul aria-label="Run entries since removed from this group">
        {removedRunItems.map(item => <li key={`${item.member.kind}-${item.membershipId}`}>
          Removed member ({item.member.language}) · {item.status}
          {item.error && <small className="staging-group-pages__secondary">{item.error}</small>}
        </li>)}
      </ul>}
      {items.length === 0 ? (
        <div className="staging-group-pages__empty">
          This group has no items yet. Use <strong>Add to staging group</strong> in a page’s three-dot menu,
          {' '}or select items in Content hub and use the same action in its selection toolbar.
        </div>
      ) : (
        <div className="staging-group-pages__table-container" role="region" aria-label="Group items" tabIndex={0}>
          <table className="staging-group-pages__table">
            <thead>
              <tr>
                <th scope="col" className="staging-group-pages__item">Item</th>
                <th scope="col">Type</th>
                <th scope="col" className="staging-group-pages__location">Location</th>
                <th scope="col">Language</th>
                <th scope="col">Added</th>
                {run && <th scope="col" className="staging-group-pages__status">Group sync</th>}
                {(canDelete || canSynchronize) && <th scope="col" className="staging-group-pages__action-column">Actions</th>}
              </tr>
            </thead>
            <tbody>
              {items.map(page => {
                const progress = runItems.get(`${page.kind}-${page.id}`);
                const added = new Date(page.addedWhen);
                return (
                  <tr key={`${page.kind}-${page.id}`}>
                    <td className="staging-group-pages__item">
                      {page.editUrl ? <Link to={page.editUrl}>{page.title}</Link> : page.title}
                      <small className="staging-group-pages__secondary">{page.pageGuid}</small>
                    </td>
                    <td>{page.kind === 'ContentItem' ? 'Content hub item' : 'Page'}</td>
                    <td className="staging-group-pages__location">{page.channel}</td>
                    <td>{page.language}</td>
                    <td>
                      <time className="staging-group-pages__added" dateTime={page.addedWhen}>
                        <span>{added.toLocaleDateString()}</span>
                        <small className="staging-group-pages__secondary">{added.toLocaleTimeString()}</small>
                      </time>
                    </td>
                    {run && <td className="staging-group-pages__status">
                      {progress?.status ?? 'Outside this run'}
                      {progress?.error && <small className="staging-group-pages__secondary">{progress.error}</small>}
                    </td>}
                    {(canDelete || canSynchronize) && <td className="staging-group-pages__action-column">
                      <div className="staging-group-pages__actions">
                        {canSynchronize && <Button label="Sync to next environment" icon="xp-arrows" size={ButtonSize.S}
                          color={ButtonColor.Secondary} disabled={!page.editUrl || startingSync || removing}
                          onClick={() => { setSyncError(null); setSyncProgress(null); setSyncGuid(null); setPendingSync(page); }} />}
                        {canDelete && <Button label="Remove from group" icon="xp-bin" size={ButtonSize.S} destructive
                          color={ButtonColor.Secondary} disabled={removing || startingSync || run?.active}
                          onClick={() => { setError(null); setPendingRemoval(page); }} />}
                      </div>
                    </td>}
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}
      <Dialog isOpen={confirmCloseRun} headline="Close interrupted group sync"
        headerCloseButton={{ tooltipText: 'Close' }} isDismissable={!closingRun} actionInProgress={closingRun}
        onClose={() => setConfirmCloseRun(false)}
        confirmAction={{ label: 'Close run', destructive: true, onClick: closeInterruptedRun }}
        cancelAction={{ label: 'Cancel', onClick: () => setConfirmCloseRun(false) }}>
        <p>Verify in Kentico Content synchronization that the interrupted job can no longer restore content before closing this run.</p>
        {runError && <p role="alert">{runError}</p>}
      </Dialog>
      <Dialog isOpen={pendingRemoval !== null} headline="Remove item from staging group"
        headerCloseButton={{ tooltipText: 'Close' }} isDismissable={!removing} actionInProgress={removing}
        onClose={() => { if (!removing) setPendingRemoval(null); }}
        confirmAction={{ label: 'Remove from group', destructive: true, disabled: run?.active, onClick: confirmRemoval }}
        cancelAction={{ label: 'Cancel', onClick: () => setPendingRemoval(null) }}>
        <p style={{ color: '#262626' }}>Remove <strong>{pendingRemoval?.title}</strong> ({pendingRemoval?.language}) from <strong>{groupName}</strong>?
          {' '}The source content and its membership in other groups will be preserved.</p>
        {error && <p role="alert">{error}</p>}
      </Dialog>
      <Dialog isOpen={pendingSync !== null} headline="Sync item to next environment"
        headerCloseButton={{ tooltipText: 'Close' }} isDismissable={!startingSync} actionInProgress={startingSync}
        onClose={closeSync}
        confirmAction={{ label: 'Sync', disabled: syncGuid !== null, onClick: confirmSync }}
        cancelAction={{ label: 'Close', onClick: closeSync }}>
        <div style={{ color: '#262626' }}>
          <p style={{ color: 'inherit' }}>Sync <strong>{pendingSync?.title}</strong> ({pendingSync?.language}) to the configured next environment?
            {' '}Kentico will transfer the current eligible content and its required dependencies. The item will stay in this group.</p>
          {syncGuid && <p role="status" style={{ color: 'inherit' }}><strong>{syncProgress?.title || 'Synchronization started'}</strong>
            {syncProgress?.description && <> — {syncProgress.description}</>}</p>}
          {syncError && <p role="alert" style={{ color: 'inherit' }}>{syncError}</p>}
        </div>
      </Dialog>
    </section>
  );
};
