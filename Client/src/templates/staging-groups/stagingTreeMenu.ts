// Xperience 31.8's tree menu dispatches a fixed set of built-in action names.
// Keep this DOM adapter isolated from the supported modal and persistence APIs.
// Recheck these native test identifiers and the modal route after Kentico upgrades.
const MENU_BUTTON = '[data-testid="tree-item-menu-button"]';
const MENU = '[data-testid="tree-item-menu"]';
const ROW = '[data-testid="tree-item-row"]';
const ACTION_ID = 'site-add-to-staging-group-action';

export const installStagingTreeMenu = () => {
  let pageUrl: string | null = null;
  let frame: number | null = null;
  const folders = new Set<string>();

  const rememberFolders = () => {
    for (const row of Array.from(document.querySelectorAll<HTMLAnchorElement>(ROW))) {
      const icon = row.querySelector('[data-testid="tree-item-leading-icon"] [data-testid]')?.getAttribute('data-testid');
      // Hovering temporarily replaces the icon with the drag handle.
      if (!icon || icon === 'xp-dots-vertical') continue;
      if (icon === 'xp-folder' || icon === 'xp-folder-open') folders.add(row.href);
      else folders.delete(row.href);
    }
  };

  const capturePage = (event: Event) => {
    const target = event.target instanceof Element ? event.target : null;
    const button = target?.closest(MENU_BUTTON);
    if (!button) return;

    pageUrl = null;
    if (frame === null) frame = window.requestAnimationFrame(updateMenu);
    const row = button.closest<HTMLAnchorElement>(ROW);
    if (!row || folders.has(row.href)) return;

    const url = new URL(row.href, window.location.origin);
    // Only actual pages in the website application; never the channel root.
    if (url.origin === window.location.origin && /\/webpages-\d+\/[^/]+_[1-9]\d*$/.test(url.pathname)) {
      url.pathname += '/add-to-staging-group';
      url.search = '';
      url.hash = '';
      pageUrl = url.href;
    }
  };

  const updateMenu = () => {
    frame = null;
    rememberFolders();
    const menu = document.querySelector<HTMLElement>(MENU);
    if (!menu) return;
    const existing = menu.querySelector<HTMLElement>(`[data-testid="${ACTION_ID}"]`);
    if (existing && existing.dataset.stagingPageUrl !== pageUrl) existing.remove();
    if (!pageUrl || menu.querySelector(`[data-testid="${ACTION_ID}"]`)) return;

    const template = menu.querySelector<HTMLElement>('[data-testid="create-action"]');
    if (!template) return; // Fail closed if a future Kentico version changes the menu.

    const action = template.cloneNode(true) as HTMLElement;
    action.dataset.testid = ACTION_ID;
    action.dataset.stagingPageUrl = pageUrl;
    action.removeAttribute('aria-disabled');
    for (const className of Array.from(action.classList)) {
      if (className.startsWith('disabled_')) action.classList.remove(className);
    }
    action.tabIndex = 0;
    const label = action.querySelector<HTMLElement>('[class^="primary-label"]');
    if (label) label.textContent = 'Add to staging group';
    else action.replaceChildren(document.createTextNode('Add to staging group'));

    const icon = action.querySelector('svg');
    if (icon) {
      // Use the native boxes glyph while retaining the menu's icon sizing/classes.
      icon.setAttribute('data-testid', 'xp-boxes');
      icon.setAttribute('viewBox', '0 0 16 16');
      icon.setAttribute('aria-hidden', 'true');
      icon.replaceChildren(...[
        'M3.5 9a.5.5 0 0 0 0 1h3a.5.5 0 0 0 0-1h-3ZM4.5 2a.5.5 0 0 0 0 1h1a.5.5 0 0 0 0-1h-1Z',
        'M.996.496a.5.5 0 0 1 .5-.5h7a.5.5 0 0 1 .5.5v5.5h.502a.5.5 0 0 1 .5.5v1.5h5.504a.5.5 0 0 1 .5.5v7a.5.5 0 0 1-.5.5H.498a.5.5 0 0 1-.5-.5v-9a.5.5 0 0 1 .5-.5h.498v-5.5Zm.5 6.5H.998v8h8v-8H1.496Zm6.5-6v5h-6v-5h6Zm2.006 14V11H12.5a.5.5 0 0 0 0-1h-2.498V8.996h5v6h-5Z',
      ].map(data => {
        const path = document.createElementNS('http://www.w3.org/2000/svg', 'path');
        path.setAttribute('d', data);
        path.setAttribute('fill', 'currentColor');
        path.setAttribute('fill-rule', 'evenodd');
        path.setAttribute('clip-rule', 'evenodd');
        return path;
      }));
    }

    const destination = pageUrl;
    const openDialog = (event: Event) => {
      event.preventDefault();
      event.stopPropagation();
      // A normal navigation preserves the administration's before-unload guard.
      window.location.assign(destination);
    };
    action.addEventListener('click', openDialog);
    action.addEventListener('keydown', event => {
      if (event.key === 'Enter' || event.key === ' ') openDialog(event);
    });
    // The menu root wraps its Paper and items containers. Insert beside the
    // native item so its background and padding expand around our action.
    template.after(action);
  };

  document.addEventListener('pointerdown', capturePage, true);
  document.addEventListener('click', capturePage, true);
  rememberFolders();
  const observer = new MutationObserver(() => {
    if (frame === null) frame = window.requestAnimationFrame(updateMenu);
  });
  observer.observe(document.body, { childList: true, subtree: true });
};
