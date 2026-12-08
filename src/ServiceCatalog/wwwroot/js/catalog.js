// Browser-only behaviour for the catalog: pan/zoom of the SVG diagram, middle-click focus,
// the double-Shift search shortcut, and clipboard access. Everything else lives in Blazor.

const MIN_ZOOM = 0.25;
const MAX_ZOOM = 2.5;

export function initGraph(host, viewport, dotnet) {
  const view = { scale: 1, x: 0, y: 0, focused: null, animation: 0 };
  host.__catalogView = view;

  const apply = () => viewport.setAttribute('transform', `translate(${view.x} ${view.y}) scale(${view.scale})`);
  view.apply = apply;

  const animateTo = (target, duration = 180) => {
    cancelAnimationFrame(view.animation);
    const from = { scale: view.scale, x: view.x, y: view.y };
    const start = performance.now();
    const step = (now) => {
      const t = Math.min(1, (now - start) / duration);
      const k = 1 - Math.pow(1 - t, 3);
      view.scale = from.scale + (target.scale - from.scale) * k;
      view.x = from.x + (target.x - from.x) * k;
      view.y = from.y + (target.y - from.y) * k;
      apply();
      if (t < 1) view.animation = requestAnimationFrame(step);
    };
    view.animation = requestAnimationFrame(step);
  };
  view.animateTo = animateTo;

  host.addEventListener('wheel', (event) => {
    event.preventDefault();
    const box = host.getBoundingClientRect();
    const px = event.clientX - box.left;
    const py = event.clientY - box.top;
    const next = clamp(view.scale * Math.exp(-event.deltaY * 0.0015), MIN_ZOOM, MAX_ZOOM);
    view.x = px - (px - view.x) * (next / view.scale);
    view.y = py - (py - view.y) * (next / view.scale);
    view.scale = next;
    view.focused = null;
    apply();
  }, { passive: false });

  // Drag anywhere to pan. A drag must not also count as a click on what is under the pointer.
  let drag = null;
  host.addEventListener('pointerdown', (event) => {
    if (event.button !== 0 || event.target.closest('button, input, textarea')) return;
    drag = { id: event.pointerId, x: event.clientX, y: event.clientY, vx: view.x, vy: view.y, moved: false };
  });
  host.addEventListener('pointermove', (event) => {
    if (!drag || drag.id !== event.pointerId) return;
    const dx = event.clientX - drag.x;
    const dy = event.clientY - drag.y;
    if (!drag.moved && Math.hypot(dx, dy) < 4) return;
    if (!drag.moved) {
      drag.moved = true;
      host.setPointerCapture(event.pointerId);
      host.classList.add('panning');
    }
    view.x = drag.vx + dx;
    view.y = drag.vy + dy;
    view.focused = null;
    apply();
  });
  const endDrag = (event) => {
    if (!drag || drag.id !== event.pointerId) return;
    if (drag.moved) {
      host.classList.remove('panning');
      const swallow = (click) => { click.stopPropagation(); click.preventDefault(); };
      window.addEventListener('click', swallow, { capture: true, once: true });
      setTimeout(() => window.removeEventListener('click', swallow, { capture: true }), 0);
    }
    drag = null;
  };
  host.addEventListener('pointerup', endDrag);
  host.addEventListener('pointercancel', endDrag);

  // Middle click: centre the clicked (or active) element at maximum zoom; a second middle click restores.
  host.addEventListener('mousedown', async (event) => {
    if (event.button !== 1) return;
    event.preventDefault();
    event.stopPropagation();
    if (view.focused) {
      const previous = view.focused;
      view.focused = null;
      animateTo(previous);
      return;
    }
    const hit = event.target.closest('[data-gid]');
    const center = await dotnet.invokeMethodAsync('MiddleClick', hit?.dataset.gid ?? null);
    if (!center) return;
    const box = host.getBoundingClientRect();
    view.focused = { scale: view.scale, x: view.x, y: view.y };
    animateTo({ scale: MAX_ZOOM, x: box.width / 2 - center[0] * MAX_ZOOM, y: box.height / 2 - center[1] * MAX_ZOOM });
  }, true);
  host.addEventListener('auxclick', (event) => { if (event.button === 1) event.preventDefault(); });
}

export function fit(host, x, y, width, height, padding = 55) {
  const view = host.__catalogView;
  if (!view) return;
  const box = host.getBoundingClientRect();
  const scale = clamp(Math.min((box.width - padding * 2) / width, (box.height - padding * 2) / height), MIN_ZOOM, MAX_ZOOM);
  view.scale = scale;
  view.x = (box.width - width * scale) / 2 - x * scale;
  view.y = (box.height - height * scale) / 2 - y * scale;
  view.focused = null;
  view.apply();
}

// Brings a region into view when part of it is off-screen; leaves the view alone otherwise.
export function ensureVisible(host, x, y, width, height, padding = 40) {
  const view = host.__catalogView;
  if (!view) return;
  const box = host.getBoundingClientRect();
  const left = x * view.scale + view.x;
  const top = y * view.scale + view.y;
  const inside = left >= 0 && top >= 0 && left + width * view.scale <= box.width && top + height * view.scale <= box.height;
  if (inside) return;
  const scale = clamp(Math.min((box.width - padding * 2) / width, (box.height - padding * 2) / height, 1.2), MIN_ZOOM, MAX_ZOOM);
  view.focused = null;
  view.animateTo({
    scale,
    x: (box.width - width * scale) / 2 - x * scale,
    y: (box.height - height * scale) / 2 - y * scale,
  }, 240);
}

export function initShortcuts(dotnet) {
  let lastShift = 0;
  document.addEventListener('keydown', (event) => {
    if (event.key === 'Escape') {
      dotnet.invokeMethodAsync('HideSearch');
      return;
    }
    if (event.key !== 'Shift' || event.repeat || event.target.closest('input, textarea, select')) return;
    const now = Date.now();
    if (now - lastShift < 450) {
      lastShift = 0;
      dotnet.invokeMethodAsync('OpenSearch');
    } else {
      lastShift = now;
    }
  });
}

export function focusFirst(selector) {
  document.querySelector(selector)?.focus();
}

export async function copyText(text) {
  await navigator.clipboard.writeText(text);
}

function clamp(value, min, max) {
  return Math.min(max, Math.max(min, value));
}
