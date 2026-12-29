// Drag and drop, right click and the keys of the replica and the page tabs (Components/DeckInput.razor). It only reports
// where things happen and whether ⌥ is down; what that means is decided in C# (Editing/). The same code serves the flat
// view, the 3D one (through the hooks deck3d.js leaves on its root) and the tabs.
const THRESHOLD = 6;
const OPEN_PAGE_MS = 700;

const isField = (element) => element?.matches?.('input, textarea, select, [contenteditable]:not([contenteditable=false])');
const somethingOnTop = () => document.querySelector('dialog[open], :popover-open');

export function attach(marker, owner) {
  const root = marker.closest('.editor');
  const cleanups = [];
  const on = (target, type, handler, options) => {
    target.addEventListener(type, handler, options);
    cleanups.push(() => target.removeEventListener(type, handler, options));
  };

  // The button of a control: in the flat view it is the key itself, in 3D the invisible one over the model.
  const button = (control, within = root) => within.querySelector(`[data-control="${control}"]`);

  let press = null;
  let menu = null;
  let opener = null;

  // ---- what is under the pointer ----

  function under(x, y) {
    const element = document.elementFromPoint(x, y);
    if (!element || !root.contains(element)) return {};
    const tab = element.closest('[data-page]');
    if (tab) return { tab: Number(tab.dataset.page) };
    const view = element.closest('.deck3d');
    if (view) return { control: element.matches('canvas') ? view.ren4Pick?.(x, y) ?? null : null };
    return { control: element.closest('[data-control]')?.dataset.control ?? null };
  }

  // ---- drag ----

  on(root, 'pointerdown', (event) => {
    if (press?.cancelled) press = null;
    if (press || event.button !== 0 || !event.isPrimary || event.ctrlKey) return;
    const tab = event.target.closest('[data-tab-drag]');
    let from;
    if (tab) {
      from = { tab: Number(tab.closest('[data-page]').dataset.page) };
    } else {
      const view = event.target.matches('.deck3d canvas') ? event.target.closest('.deck3d') : null;
      const control = view ? view.ren4Pick?.(event.clientX, event.clientY) : event.target.closest('[data-control]')?.dataset.control;
      const source = control ? button(control, view ?? root) : null;
      if (!source?.hasAttribute('data-draggable') || source.disabled) return;
      // Dragging from a control with something moves that; the model turns from anywhere else.
      if (view) event.stopPropagation();
      from = { control, view };
    }
    press = {
      ...from, pointer: event.pointerId, startX: event.clientX, startY: event.clientY,
      x: event.clientX, y: event.clientY, alt: event.altKey, live: false,
    };
  }, true);

  on(window, 'pointermove', (event) => {
    if (!press || press.cancelled || event.pointerId !== press.pointer) return;
    Object.assign(press, { x: event.clientX, y: event.clientY, alt: event.altKey });
    if (!press.live) {
      if (Math.hypot(press.x - press.startX, press.y - press.startY) < THRESHOLD) return;
      // The button went up somewhere that did not tell.
      if (!event.buttons) {
        press = null;
        return;
      }
      begin(press);
    }
    follow();
  });

  function begin(current) {
    current.live = true;
    document.body.classList.add('dragging');
    window.getSelection()?.removeAllRanges();
    current.started = owner.invokeMethodAsync('OnDragStart', current.control ?? null, current.tab ?? null).then((json) => {
      if (press !== current || current.cancelled || !json) return;
      current.ghost = ghost(JSON.parse(json));
      follow();
    });
  }

  function ghost({ name, image }) {
    const element = document.createElement('div');
    element.className = 'drag-ghost';
    element.setAttribute('aria-hidden', 'true');
    const picture = element.appendChild(document.createElement('div'));
    picture.className = 'drag-picture';
    if (image) {
      const icon = picture.appendChild(document.createElement('img'));
      icon.src = image;
      icon.alt = '';
    }
    picture.appendChild(document.createElement('span')).textContent = name;
    element.appendChild(document.createElement('div')).className = 'drag-verb';
    document.body.append(element);
    return element;
  }

  async function follow() {
    const current = press;
    if (!current?.ghost || current.cancelled) return;
    current.ghost.classList.toggle('flip', current.x > innerWidth - 340);
    current.ghost.style.left = `${current.x}px`;
    current.ghost.style.top = `${current.y}px`;
    const at = under(current.x, current.y);
    hover(current, at.tab ?? null);
    const sequence = (current.sequence = (current.sequence ?? 0) + 1);
    const json = await owner.invokeMethodAsync('OnDragOver', at.control ?? null, at.tab ?? null, current.alt);
    if (press !== current || current.cancelled || sequence !== current.sequence) return;
    show(current, JSON.parse(json));
  }

  // Resting on a tab opens its page.
  function hover(current, tab) {
    if (current.hover === tab) return;
    clearTimeout(current.timer);
    root.querySelector('[data-opening]')?.removeAttribute('data-opening');
    current.hover = tab;
    const item = tab === null ? null : root.querySelector(`[data-page="${tab}"]`);
    if (!item || current.control === undefined || item.hasAttribute('data-current')) return;
    item.setAttribute('data-opening', '');
    current.timer = setTimeout(async () => {
      item.removeAttribute('data-opening');
      await owner.invokeMethodAsync('OnDragHover', tab);
      // The page is drawn by the next frame.
      requestAnimationFrame(() => requestAnimationFrame(follow));
    }, OPEN_PAGE_MS);
  }

  function show(current, hint) {
    current.ghost.classList.toggle('no', hint.refused);
    current.ghost.querySelector('.drag-verb').textContent = hint.verb;
    mark(hint);
  }

  function mark(hint) {
    for (const element of root.querySelectorAll('[data-drop]')) element.removeAttribute('data-drop');
    if (hint) {
      for (const [kind, controls] of [['source', hint.source], ['target', hint.target], ['swap', hint.swapBack]]) {
        for (const control of controls) button(control)?.setAttribute('data-drop', kind);
      }
      if (hint.tab !== null && hint.tab !== undefined) root.querySelector(`[data-page="${hint.tab}"]`)?.setAttribute('data-drop', 'target');
    }
    for (const view of root.querySelectorAll('.deck3d')) view.ren4Mark?.(hint);
  }

  function clear(current) {
    clearTimeout(current.timer);
    current.ghost?.remove();
    document.body.classList.remove('dragging');
    root.querySelector('[data-opening]')?.removeAttribute('data-opening');
    mark(null);
  }

  // Keeps the press until the button goes up, so letting go does not click.
  function cancel() {
    if (!press) return;
    if (!press.live) {
      press = null;
      return;
    }
    if (press.cancelled) return;
    press.cancelled = true;
    clear(press);
    press.started.then(() => owner.invokeMethodAsync('OnDragCancel'));
  }

  function swallowClick() {
    const swallow = (event) => {
      event.stopPropagation();
      event.preventDefault();
    };
    window.addEventListener('click', swallow, { capture: true, once: true });
    setTimeout(() => window.removeEventListener('click', swallow, { capture: true }), 0);
  }

  on(window, 'pointerup', (event) => {
    const current = press;
    if (!current || event.pointerId !== current.pointer) return;
    press = null;
    if (!current.live) {
      // The model never saw this press, so its click is made here.
      if (current.view) button(current.control, current.view)?.click();
      return;
    }
    swallowClick();
    if (current.cancelled) return;
    const at = under(event.clientX, event.clientY);
    const alt = event.altKey;
    clear(current);
    current.started.then(() => owner.invokeMethodAsync('OnDrop', at.control ?? null, at.tab ?? null, alt)).then(followSelection);
  });

  const abandon = () => {
    cancel();
    press = null;
  };
  on(window, 'pointercancel', abandon);
  on(window, 'blur', abandon);

  // The browser's own drag of an image or a selection would take the pointer away.
  on(root, 'dragstart', (event) => {
    if (!event.target.closest?.('.deck, .deck3d, .page-tabs')) return;
    event.preventDefault();
    event.stopPropagation();
  });

  // ---- focus ----

  // The keys act on the focused control before the selected one, so the focus never stays behind on another.
  function followSelection() {
    requestAnimationFrame(() => requestAnimationFrame(() => {
      if (document.activeElement?.matches('[data-control]')) {
        root.querySelector('[data-control][aria-pressed="true"]')?.focus({ preventScroll: true });
      }
    }));
  }

  // Whether the focus came with the keyboard is noted as it arrives: by the time a key is handled, the browser may
  // already be showing the ring because of that very key.
  let keyboardFocus = null;
  on(root, 'focusin', (event) => {
    keyboardFocus = event.target.matches(':focus-visible') ? event.target : null;
  });

  // A click on the 3D model does not move the focus by itself.
  on(root, 'click', (event) => {
    const clicked = event.target.closest?.('[data-control]');
    if (clicked && document.activeElement?.matches('[data-control]')) clicked.focus({ preventScroll: true });
  });

  // ---- menus ----

  function request(control, tab, from, x, y) {
    opener = { element: from, control };
    owner.invokeMethodAsync('OnMenuRequest', control, tab, x, y);
  }

  on(root, 'contextmenu', (event) => {
    if (press?.live) {
      event.preventDefault();
      return;
    }
    press = null;
    if (isField(event.target)) return;
    const tab = event.target.closest('[data-page]');
    if (tab) {
      event.preventDefault();
      request(null, Number(tab.dataset.page), tab.querySelector('[data-tab-drag]'), event.clientX, event.clientY);
      return;
    }
    const view = event.target.matches('.deck3d canvas') ? event.target.closest('.deck3d') : null;
    const control = view ? view.ren4Pick?.(event.clientX, event.clientY) : event.target.closest('[data-control]')?.dataset.control;
    const source = control ? button(control, view ?? root) : null;
    if (!source || source.disabled) return;
    event.preventDefault();
    request(control, null, source, event.clientX, event.clientY);
  });

  // Which control a key is about, if it is ours at all, is decided in C# (Editing/ControlKeys.cs). It is asked at
  // once, because what the browser would do with the key depends on the answer.
  function claim(key, target) {
    const control = target.closest?.('[data-control]') ?? null;
    return owner.invokeMethod('ClaimKey', key, control?.dataset.control ?? null,
      control !== null && control === keyboardFocus, root.querySelector('.hotkey-keys.recording') !== null);
  }

  function menuByKeyboard(event) {
    const target = event.target;
    if (somethingOnTop() || isField(target)) return;
    const tab = target.closest?.('[data-page]');
    const control = tab ? null : claim('menu', target);
    const source = tab ? tab.querySelector('[data-tab-drag]') : control && button(control);
    if (!source) return;
    event.preventDefault();
    const area = source.getBoundingClientRect();
    request(control, tab ? Number(tab.dataset.page) : null, source, area.left, area.bottom);
  }

  function controlKey(event) {
    if (event.altKey || event.shiftKey) return null;
    if (event.metaKey || event.ctrlKey) return { c: 'copy', v: 'paste', d: 'duplicate' }[event.key.toLowerCase()] ?? null;
    return event.key === 'Backspace' || event.key === 'Delete' ? 'delete' : null;
  }

  on(window, 'keydown', (event) => {
    if (press?.live && !press.cancelled) {
      // While something is in the air the keys are about the drag.
      event.preventDefault();
      event.stopImmediatePropagation();
      if (event.key === 'Escape') {
        cancel();
      } else if (event.key === 'Alt') {
        press.alt = true;
        follow();
      }
      return;
    }
    if (menu) return;
    if ((event.shiftKey && event.key === 'F10') || event.key === 'ContextMenu') {
      menuByKeyboard(event);
      return;
    }
    const key = controlKey(event);
    const target = event.target;
    if (!key || event.repeat || event.defaultPrevented || somethingOnTop() || isField(target)) return;
    // With nothing in particular focused the target is an ancestor of the editor: the body, or <main> after a click
    // that focused no button (on the 3D model, and in Safari on any button).
    if (!root.contains(target) && !target.contains?.(root)) return;
    if (target.closest?.('.page-tabs')) return;
    if (key === 'copy' && String(window.getSelection())) return;
    const control = claim(key, target);
    if (!control) return;
    event.preventDefault();
    owner.invokeMethodAsync('OnControlKey', key, control).then(followSelection);
  }, true);

  on(window, 'keyup', (event) => {
    if (!press?.live || press.cancelled || event.key !== 'Alt') return;
    press.alt = false;
    follow();
  }, true);

  function closeMenu(restore) {
    if (!menu) return;
    for (const cleanup of menu.cleanups) cleanup();
    menu = null;
    if (!restore || !opener) return;
    const back = opener.element?.isConnected ? opener.element : opener.control ? button(opener.control) : null;
    back?.focus({ preventScroll: true });
  }

  function openMenu(element, x, y, anchor) {
    closeMenu(false);
    if (anchor) {
      const area = anchor.getBoundingClientRect();
      [x, y] = [area.left, area.bottom + 4];
      opener = { element: anchor, control: null };
    }
    const own = (menu = { cleanups: [] });
    const listen = (target, type, handler, options) => {
      target.addEventListener(type, handler, options);
      own.cleanups.push(() => target.removeEventListener(type, handler, options));
    };
    const dismiss = (restore) => {
      closeMenu(restore);
      owner.invokeMethodAsync('OnMenuDismissed');
    };
    element.showPopover();
    const place = () => {
      element.style.left = `${Math.max(4, Math.min(x, innerWidth - element.offsetWidth - 4))}px`;
      element.style.top = `${Math.max(4, Math.min(y, innerHeight - element.offsetHeight - 4))}px`;
    };
    place();
    // A submenu that opens makes the menu taller.
    const sizes = new ResizeObserver(place);
    sizes.observe(element);
    own.cleanups.push(() => sizes.disconnect());

    const items = () => [...element.querySelectorAll('[role=menuitem]:not(:disabled)')];
    items()[0]?.focus({ preventScroll: true });

    listen(window, 'pointerdown', (event) => {
      if (!element.contains(event.target)) dismiss(false);
    }, true);
    listen(window, 'blur', () => dismiss(false));
    listen(window, 'resize', () => dismiss(true));
    listen(window, 'scroll', (event) => {
      if (!element.contains(event.target)) dismiss(true);
    }, true);
    listen(window, 'keydown', (event) => {
      const all = items();
      const focused = document.activeElement;
      const at = all.indexOf(focused);
      const go = { ArrowDown: at + 1, ArrowUp: at < 0 ? -1 : at - 1, Home: 0, End: -1 }[event.key];
      if (go !== undefined) {
        all.at(go % all.length)?.focus();
      } else if (event.key === 'Escape' || event.key === 'Tab') {
        dismiss(true);
      } else if (event.key === 'ArrowRight' && focused?.getAttribute('aria-expanded') === 'false') {
        focused.click();
        requestAnimationFrame(() => focused.nextElementSibling?.querySelector('[role=menuitem]:not(:disabled)')?.focus());
      } else if (event.key === 'ArrowLeft' && focused?.closest('.submenu')) {
        const parent = focused.closest('.submenu').previousElementSibling;
        parent.focus();
        parent.click();
      } else {
        return;
      }
      event.preventDefault();
      event.stopImmediatePropagation();
    }, true);
  }

  return {
    openMenu,
    closeMenu,
    followSelection,
    dispose() {
      closeMenu(false);
      if (press?.live) clear(press);
      press = null;
      for (const cleanup of cleanups) cleanup();
    },
  };
}
