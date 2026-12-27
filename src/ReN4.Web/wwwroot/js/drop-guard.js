// A file dropped where nothing takes it must never make the browser open it and leave the editor with its draft.
for (const type of ['dragover', 'drop']) {
  window.addEventListener(type, (event) => {
    // Whoever takes files has already claimed the event; a file input takes them on its own.
    if (event.defaultPrevented || !event.dataTransfer?.types.includes('Files') || event.target.matches?.('input[type=file]')) return;
    event.preventDefault();
    if (type === 'dragover') event.dataTransfer.dropEffect = 'none';
  });
}
