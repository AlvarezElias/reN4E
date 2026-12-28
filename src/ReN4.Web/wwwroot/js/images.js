// The image picker: dropping and pasting fill the same file input as «Subir archivo», so the three behave the same.

const isTextField = (target) => target?.matches?.('input:not([type=file]), textarea, [contenteditable]');

export function attach(root) {
  // A drag that started in the page (a key, a page tab, a thumbnail) is not a file the user brought.
  let inside = false;
  const incoming = (event) => !inside && event.dataTransfer?.types.includes('Files');

  const give = (files) => {
    // A dialog on top is its own task: an image brought meanwhile must not compete with what it is about to apply.
    if (document.querySelector('dialog[open]')) return;
    const file = [...files].find((f) => f.type.startsWith('image/')) ?? files[0];
    const input = root.querySelector('input[type=file][data-drop-target]');
    if (!file || !input) return;
    const data = new DataTransfer();
    data.items.add(file);
    input.files = data.files;
    input.dispatchEvent(new Event('change', { bubbles: true }));
  };

  // The input of the GIPHY key file takes its own drops.
  const otherInput = (event) => event.target.matches?.('input[type=file]:not([data-drop-target])');

  const over = (event) => {
    if (!incoming(event) || otherInput(event)) return;
    event.preventDefault();
    event.dataTransfer.dropEffect = 'copy';
    root.dataset.dropping = '';
  };
  const leave = (event) => {
    if (!root.contains(event.relatedTarget)) delete root.dataset.dropping;
  };
  const drop = (event) => {
    delete root.dataset.dropping;
    if (!incoming(event) || otherInput(event)) return;
    event.preventDefault();
    give(event.dataTransfer.files);
  };
  const paste = (event) => {
    if (document.querySelector('dialog[open]')) return;
    const files = [...(event.clipboardData?.files ?? [])].filter((f) => f.type.startsWith('image/'));
    // Text copied together with a picture of it still pastes as text into a field.
    if (files.length === 0 || (isTextField(event.target) && event.clipboardData.types.includes('text/plain'))) return;
    event.preventDefault();
    give(files);
  };
  const keys = (event) => {
    const target = event.target;
    if (target.matches?.('[data-cell]') && /^(Arrow|Home$|End$)/.test(event.key)) {
      event.preventDefault();
    } else if (target.matches?.('[data-image-search]')) {
      if (event.key === 'ArrowDown') {
        event.preventDefault();
      } else if (event.key === 'Escape' && target.value) {
        // The first Escape empties the field; handled here so it works the same in every browser.
        event.preventDefault();
        target.value = '';
        target.dispatchEvent(new Event('input', { bubbles: true }));
      }
    }
  };
  const dragStart = () => { inside = true; };
  const dragEnd = () => { inside = false; };

  const listeners = [
    [root, 'dragenter', over], [root, 'dragover', over], [root, 'dragleave', leave], [root, 'drop', drop], [root, 'keydown', keys],
    [document, 'paste', paste], [document, 'dragstart', dragStart], [document, 'dragend', dragEnd], [document, 'drop', dragEnd],
  ];
  for (const [target, type, listener] of listeners) target.addEventListener(type, listener);
  return {
    dispose() {
      for (const [target, type, listener] of listeners) target.removeEventListener(type, listener);
    },
  };
}

// Reads an image before the replica points at it, so the key never goes blank. The last ones are kept in memory.
const recent = [];
export function preload(url) {
  return new Promise((resolve) => {
    const image = new Image();
    const done = () => resolve();
    image.onload = () => image.decode().then(done, done);
    image.onerror = done;
    setTimeout(done, 8000);
    image.src = url;
    recent.push(image);
    if (recent.length > 8) recent.shift();
  });
}

// How many cells fit in a row of the compact grids: the arrow keys move by it and «two rows» depends on it. It is read
// from an empty grid with the same style, which keeps its tracks.
export function watchColumns(probe, owner) {
  let last = 0;
  const report = () => {
    if (probe.clientWidth === 0) return;
    const columns = getComputedStyle(probe).gridTemplateColumns.split(' ').filter(Boolean).length;
    if (columns === 0 || columns === last) return;
    last = columns;
    owner.invokeMethodAsync('OnColumns', columns);
  };
  const observer = new ResizeObserver(report);
  observer.observe(probe);
  report();
  return { dispose() { observer.disconnect(); } };
}

export function reducedMotion() {
  return matchMedia('(prefers-reduced-motion: reduce)').matches;
}
