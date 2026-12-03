// The CSP forbids inline scripts, so even this placeholder lives in its own file.
(async () => {
  const text = (id, value) => { document.getElementById(id).textContent = value; };
  try {
    const status = await fetch('/api/status');
    if (!status.ok) throw new Error(String(status.status));
    const data = await status.json();
    text('user', data.userId);
    text('device', data.device.connection === 'Connected' ? 'conectado' : 'no conectado');
    text('profiles', String(data.profiles.length));
  } catch {
    document.getElementById('message').hidden = false;
  }
})();
