import { Icon } from '../icons';
import { current, live, store } from '../state';
import type { Ctx, Page } from './page';

const statusText = (status: string | null | undefined): string => {
  switch (status) {
    case 'streaming':
      return 'Midiendo';
    case 'starting':
      return 'Iniciando…';
    case 'noReading':
      return 'Sin lectura';
    case 'failed':
      return 'No disponible';
    case 'off':
      return 'Desactivado';
    default:
      return '—';
  }
};

const zoneOf = (bpm: number): { name: string; hint: string } => {
  if (bpm < 50) return { name: 'Reposo muy bajo', hint: 'Por debajo de lo normal en reposo' };
  if (bpm < 60) return { name: 'Reposo', hint: 'Ritmo en reposo' };
  if (bpm < 100) return { name: 'Normal', hint: 'Rango habitual en actividad ligera' };
  if (bpm < 140) return { name: 'Actividad', hint: 'Esfuerzo moderado' };
  return { name: 'Alto', hint: 'Esfuerzo intenso' };
};

const fmtTime = (d: Date): string =>
  d.toLocaleTimeString(undefined, { hour: '2-digit', minute: '2-digit', second: '2-digit' });

export const createHeartRate = (ctx: Ctx): Page => {
  void ctx;

  // Latest reading and a rolling history for the sparkline.
  const HISTORY = 120;
  let history: { bpm: number; at: number }[] = [];
  let lastAt: number | null = null;
  let lastBpm = -1;

  let bpmEl!: HTMLSpanElement;
  let unitEl!: HTMLSpanElement;
  let zoneEl!: HTMLElement;
  let zoneHintEl!: HTMLDivElement;
  let statusValueEl!: HTMLSpanElement;
  let updatedValueEl!: HTMLSpanElement;
  let minValueEl!: HTMLSpanElement;
  let avgValueEl!: HTMLSpanElement;
  let maxValueEl!: HTMLSpanElement;
  let canvas!: HTMLCanvasElement;
  let emptyEl!: HTMLDivElement;
  let cardEl!: HTMLElement;

  const el = (
    <div class="wp-page wp-hr">
      <section class="wp-hr__card wp-card" ref={cardEl}>
        <div class="wp-hr__head">
          <span class="wp-hr__glyph">
            <Icon name="heart" />
          </span>
          <span class="wp-hr__zone" ref={zoneEl}>
            Sin datos
          </span>
        </div>
        <div class="wp-hr__bpm">
          <span ref={bpmEl}>--</span>
          <span class="wp-hr__unit" ref={unitEl}>
            lpm
          </span>
        </div>
        <div class="wp-hr__hint" ref={zoneHintEl}>
          Activa el ritmo cardíaco para empezar a medir.
        </div>
        <canvas class="wp-hr__chart" ref={canvas} />
        <div class="wp-hr__empty" ref={emptyEl} hidden>
          Todavía sin lecturas
        </div>
      </section>

      <section class="wp-group">
        <h2 class="wp-group__title">Sesión actual</h2>
        <div class="wp-list">
          <div class="wp-row">
            <span class="wp-row__text">
              <span class="wp-row__title">Estado</span>
            </span>
            <span class="wp-row__end">
              <span class="wp-row__value" ref={statusValueEl} />
            </span>
          </div>
          <div class="wp-row">
            <span class="wp-row__text">
              <span class="wp-row__title">Última lectura</span>
            </span>
            <span class="wp-row__end">
              <span class="wp-row__value" ref={updatedValueEl} />
            </span>
          </div>
          <div class="wp-row">
            <span class="wp-row__text">
              <span class="wp-row__title">Mínimo</span>
            </span>
            <span class="wp-row__end">
              <span class="wp-row__value" ref={minValueEl} />
            </span>
          </div>
          <div class="wp-row">
            <span class="wp-row__text">
              <span class="wp-row__title">Media</span>
            </span>
            <span class="wp-row__end">
              <span class="wp-row__value" ref={avgValueEl} />
            </span>
          </div>
          <div class="wp-row">
            <span class="wp-row__text">
              <span class="wp-row__title">Máximo</span>
            </span>
            <span class="wp-row__end">
              <span class="wp-row__value" ref={maxValueEl} />
            </span>
          </div>
        </div>
      </section>
    </div>
  ) as HTMLDivElement;

  const draw = (): void => {
    const dpr = window.devicePixelRatio || 1;
    const w = canvas.clientWidth || 640;
    const h = 120;
    canvas.width = Math.round(w * dpr);
    canvas.height = Math.round(h * dpr);
    const ctx2d = canvas.getContext('2d');
    if (!ctx2d) {
      return;
    }
    ctx2d.setTransform(dpr, 0, 0, dpr, 0, 0);
    ctx2d.clearRect(0, 0, w, h);

    const accent =
      getComputedStyle(document.documentElement).getPropertyValue('--accent')?.trim() ||
      '#4da3ff';
    if (history.length < 2) {
      return;
    }

    const values = history.map((p) => p.bpm);
    const lo = Math.min(...values) - 4;
    const hi = Math.max(...values) + 4;
    const span = hi - lo || 1;
    const pad = 10;
    const x = (i: number): number => pad + (i * (w - pad * 2)) / (history.length - 1);
    const y = (v: number): number => h - pad - ((v - lo) / span) * (h - pad * 2);

    ctx2d.beginPath();
    history.forEach((p, i) => {
      const px = x(i);
      const py = y(p.bpm);
      if (i === 0) {
        ctx2d.moveTo(px, py);
      } else {
        ctx2d.lineTo(px, py);
      }
    });

    const grad = ctx2d.createLinearGradient(0, 0, 0, h);
    grad.addColorStop(0, `${accent}55`);
    grad.addColorStop(1, `${accent}00`);
    ctx2d.lineTo(x(history.length - 1), h);
    ctx2d.lineTo(x(0), h);
    ctx2d.closePath();
    ctx2d.fillStyle = grad;
    ctx2d.fill();

    ctx2d.beginPath();
    history.forEach((p, i) => {
      const px = x(i);
      const py = y(p.bpm);
      if (i === 0) {
        ctx2d.moveTo(px, py);
      } else {
        ctx2d.lineTo(px, py);
      }
    });
    ctx2d.strokeStyle = accent;
    ctx2d.lineWidth = 2;
    ctx2d.lineJoin = 'round';
    ctx2d.stroke();

    const last = history[history.length - 1];
    ctx2d.beginPath();
    ctx2d.arc(x(history.length - 1), y(last.bpm), 3.5, 0, Math.PI * 2);
    ctx2d.fillStyle = accent;
    ctx2d.fill();
  };

  const setStats = (): void => {
    if (history.length === 0) {
      minValueEl.textContent = '—';
      avgValueEl.textContent = '—';
      maxValueEl.textContent = '—';
      return;
    }
    const values = history.map((p) => p.bpm);
    const min = Math.min(...values);
    const max = Math.max(...values);
    const avg = Math.round(values.reduce((a, b) => a + b, 0) / values.length);
    minValueEl.textContent = `${min} lpm`;
    avgValueEl.textContent = `${avg} lpm`;
    maxValueEl.textContent = `${max} lpm`;
  };

  const render = (): void => {
    const d = current();
    const st = d ? live(d) : null;
    const bpm = st ? st.heartRateBpm : store.state?.heartRateBpm ?? null;
    const status = st ? st.heartRate : store.state?.heartRate ?? null;

    statusValueEl.textContent = statusText(status);
    updatedValueEl.textContent = lastAt ? fmtTime(new Date(lastAt)) : '—';

    bpmEl.textContent = bpm == null ? '--' : String(bpm);
    unitEl.hidden = bpm == null;

    if (bpm != null) {
      const zone = zoneOf(bpm);
      zoneEl.textContent = zone.name;
      zoneHintEl.textContent = zone.hint;
      cardEl.dataset.zone = zone.name;
    } else {
      zoneEl.textContent = status === 'off' ? 'Desactivado' : 'Sin datos';
      zoneHintEl.textContent = 'Activa el ritmo cardíaco para empezar a medir.';
      delete cardEl.dataset.zone;
    }

    emptyEl.hidden = history.length > 0;
    canvas.style.display = history.length > 1 ? '' : 'none';

    setStats();
    draw();
  };

  const sample = (): void => {
    const d = current();
    const st = d ? live(d) : null;
    const bpm = st ? st.heartRateBpm : store.state?.heartRateBpm ?? null;
    if (bpm == null) {
      return;
    }
    const now = Date.now();
    if (bpm === lastBpm && lastAt != null && now - lastAt < 2000) {
      return;
    }
    lastBpm = bpm;
    lastAt = now;
    history.push({ bpm, at: now });
    if (history.length > HISTORY) {
      history = history.slice(history.length - HISTORY);
    }
    render();
  };

  render();

  // Sample once a second while the page is mounted so the sparkline and stats stay fresh.
  let timer: number | null = null;
  const start = (): void => {
    if (timer === null) {
      timer = window.setInterval(sample, 1000);
    }
  };
  const stop = (): void => {
    if (timer !== null) {
      window.clearInterval(timer);
      timer = null;
    }
  };
  start();

  return {
    el,
    sections: {
      features: () => {
        render();
        start();
      },
    },
    leave: stop,
  };
};
