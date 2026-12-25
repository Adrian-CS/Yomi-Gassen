// El almacenamiento puede estar bloqueado (modo privado, cookies desactivadas): entonces no se recuerda nada.
window.yomi = {
  load(key) {
    try { return localStorage.getItem(key); } catch { return null; }
  },
  save(key, value) {
    try { localStorage.setItem(key, value); } catch { /* sin almacenamiento */ }
  },
  setLanguage(code) { document.documentElement.lang = code; },
  isTouch: () => matchMedia('(pointer: coarse)').matches,
  async copy(text) {
    try { await navigator.clipboard.writeText(text); return true; } catch { return false; }
  },
};

// Con ratón, seguir recibiendo el gesto aunque el puntero salga de la tecla (al tacto ya ocurre solo).
document.addEventListener('pointerdown', (e) => {
  e.target.closest?.('.kb-key')?.setPointerCapture(e.pointerId);
});
