// Keyboard shortcuts for the editor. Kept apart from the page because the CSP does not allow inline scripts.
let handler = null;

function isTextField(target) {
  if (!target) return false;
  const tag = target.tagName;
  return tag === 'INPUT' || tag === 'TEXTAREA' || tag === 'SELECT' || target.isContentEditable === true;
}

// Escape leaves the part being edited, unless something closer to the user has its own use for it.
function goBack(event, dotNetRef) {
  const target = event.target;
  if (event.defaultPrevented || document.querySelector('dialog[open], :popover-open') || target.closest?.('[data-escape]')) return;
  if (target.type === 'search' && target.value) return;
  dotNetRef.invokeMethodAsync('OnShortcut', 'back');
}

export function register(dotNetRef) {
  unregister();
  handler = (event) => {
    if (event.key === 'Escape') {
      goBack(event, dotNetRef);
      return;
    }
    if (!(event.ctrlKey || event.metaKey) || event.altKey) return;
    const key = event.key.toLowerCase();
    if (document.querySelector('dialog.modal-backdrop')) {
      if (key === 's') event.preventDefault();
      return;
    }
    if (key === 's') {
      event.preventDefault();
      dotNetRef.invokeMethodAsync('OnShortcut', 'save');
    } else if ((key === 'z' || key === 'y') && !isTextField(event.target)) {
      // Inside a text field the browser's own undo handles the typing.
      event.preventDefault();
      dotNetRef.invokeMethodAsync('OnShortcut', key === 'y' || event.shiftKey ? 'redo' : 'undo');
    }
  };
  document.addEventListener('keydown', handler);
}

export function unregister() {
  if (handler) document.removeEventListener('keydown', handler);
  handler = null;
}

// Native modality keeps background controls inert. Blazor owns dismissal, including busy dialogs.
export function showDialog(dialog) {
  if (!dialog?.isConnected || dialog.open) return;
  const trigger = document.activeElement;
  dialog.addEventListener('cancel', event => event.preventDefault());
  dialog.showModal();
  const observer = new MutationObserver(() => {
    if (dialog.isConnected) return;
    observer.disconnect();
    if (trigger?.isConnected && document.activeElement === document.body) trigger.focus();
  });
  observer.observe(document.body, {childList: true, subtree: true});
}

// Align the heading and its fields together below the sticky toolbar.
export function reveal(target, narrowOnly) {
  if (!target?.isConnected || (narrowOnly && !matchMedia('(max-width: 1000px)').matches)) return;
  target.focus({preventScroll: true});
  target.scrollIntoView({block: 'start'});
}

// Moves the focus into a part that just opened, or back to the row it was opened from: to the first selector that is there.
export function focusIn(root, selectors) {
  const target = root?.isConnected ? selectors.map((selector) => root.querySelector(selector)).find(Boolean) : null;
  if (!target) return;
  target.focus({preventScroll: true});
  target.scrollIntoView({block: 'nearest'});
  if (target.matches('[data-select]')) target.select();
}

const NAMED_KEYS = {
  Space: 'space', Enter: 'return', NumpadEnter: 'return', Tab: 'tab', Escape: 'esc', Backspace: 'delete', Delete: 'forwarddelete',
  ArrowLeft: 'left', ArrowRight: 'right', ArrowUp: 'up', ArrowDown: 'down', Home: 'home', End: 'end', PageUp: 'pageup', PageDown: 'pagedown',
  Minus: '-', Equal: '=', BracketLeft: '[', BracketRight: ']', Backslash: '\\', Semicolon: ';', Quote: "'", Comma: ',', Period: '.',
  Slash: '/', Backquote: '`',
};

// The device presses a physical key, so what counts is which key it was and not the character it writes.
function keyName(code) {
  if (/^Key[A-Z]$/.test(code)) return code[3].toLowerCase();
  if (/^Digit\d$/.test(code)) return code[5];
  if (/^F([1-9]|1\d|20)$/.test(code)) return code.toLowerCase();
  return NAMED_KEYS[code] ?? null;
}

// Listens for one shortcut on a focused element. Reports null when it is cancelled with Escape or by leaving.
export function recordKeys(element, dotNetRef) {
  const started = performance.now();
  const finish = (keys) => {
    element.removeEventListener('keydown', onKey);
    element.removeEventListener('blur', onBlur);
    dotNetRef.invokeMethodAsync('OnRecorded', keys);
  };
  const onBlur = () => finish(null);
  const onKey = (event) => {
    event.preventDefault();
    event.stopPropagation();
    const modifiers = [event.ctrlKey && 'ctrl', event.altKey && 'alt', event.shiftKey && 'shift', event.metaKey && 'cmd'].filter(Boolean);
    if (event.code === 'Escape' && modifiers.length === 0) {
      finish(null);
      return;
    }
    // The Enter or Space that started the recording is not the shortcut.
    const starting = modifiers.length === 0 && /^(Enter|Space)$/.test(event.code) && performance.now() - started < 400;
    const key = event.repeat || starting ? null : keyName(event.code);
    if (key) finish([...modifiers, key].join('+'));
  };
  element.addEventListener('keydown', onKey);
  element.addEventListener('blur', onBlur);
  element.focus();
}
