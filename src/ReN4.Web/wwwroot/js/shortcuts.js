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
