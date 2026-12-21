// Keyboard shortcuts for the editor. Kept apart from the page because the CSP does not allow inline scripts.
let handler = null;

function isTextField(target) {
  if (!target) return false;
  const tag = target.tagName;
  return tag === 'INPUT' || tag === 'TEXTAREA' || tag === 'SELECT' || target.isContentEditable === true;
}

export function register(dotNetRef) {
  unregister();
  handler = (event) => {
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
