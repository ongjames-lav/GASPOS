import { useEffect, useMemo, useRef, useState, type PointerEvent } from 'react';
import { errorMessage } from '../api';
import { Banner } from '../components/ui';
import type { FloorPlan, FloorPlanWrite, ZoneKind } from '../types';
import { GRID, KINDS, clampInto, colorOf, rotated, snap } from './geometry';
import { Room3D } from './Room3D';

const DEFAULT_ROOM = { width: 300, height: 150 };

const field = 'h-11 rounded-xl border border-outline-variant bg-white px-3 text-[14px] text-on-surface outline-none focus:border-brand';
const button = 'h-12 rounded-xl bg-surface-container-low px-4 text-[14px] font-medium text-on-surface disabled:opacity-50';

interface Piece {
  /** Negative while the piece is new and not saved yet. */
  id: number;
  name: string;
  kind: ZoneKind;
  x: number;
  y: number;
  width: number;
  height: number;
  rise: number;
  used: number;
}

type Drag = { mode: 'move' | 'resize'; id: number; from: { x: number; y: number }; start: Piece };

/**
 * The layout builder: the room from above on a grid, a tray of pieces to drop, and the same room in 3D beside it.
 * Tap a piece to drop it, drag to move, drag its corner to resize, Rotate to turn it a quarter.
 */
export function Builder({ plan, onSave, onCancel }: { plan: FloorPlan; onSave: (plan: FloorPlanWrite) => Promise<void>; onCancel: () => void }) {
  const initial = useMemo(() => plan.zones.map((z): Piece => ({ id: z.id, name: z.name, kind: z.kind, x: z.x, y: z.y, width: z.width, height: z.height, rise: z.rise, used: z.used })), [plan]);
  const [pieces, setPieces] = useState<Piece[]>(initial);
  const [room, setRoom] = useState(plan.width > 0 && plan.height > 0 ? { width: plan.width, height: plan.height } : DEFAULT_ROOM);
  const [selected, setSelected] = useState<number | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [scale, setScale] = useState(2);
  const svg = useRef<SVGSVGElement>(null);
  const drag = useRef<Drag | null>(null);
  const nextId = useRef(-1);

  const dirty = JSON.stringify(pieces) !== JSON.stringify(initial) || room.width !== (plan.width || DEFAULT_ROOM.width) || room.height !== (plan.height || DEFAULT_ROOM.height);

  useEffect(() => {
    if (!dirty) return;
    const warn = (event: BeforeUnloadEvent) => event.preventDefault();
    window.addEventListener('beforeunload', warn);
    return () => window.removeEventListener('beforeunload', warn);
  }, [dirty]);

  useEffect(() => {
    const element = svg.current;
    if (!element) return;
    const observer = new ResizeObserver(() => setScale(element.clientWidth / room.width || 2));
    observer.observe(element);
    return () => observer.disconnect();
  }, [room.width]);

  const change = (id: number, patch: Partial<Piece>) => setPieces((current) => current.map((p) => (p.id === id ? { ...p, ...patch } : p)));
  const chosen = pieces.find((p) => p.id === selected) ?? null;

  const add = (kind: ZoneKind) => {
    const spec = KINDS.find((k) => k.kind === kind)!;
    let n = 1;
    const taken = new Set(pieces.map((p) => p.name.toLowerCase()));
    while (taken.has(`${spec.label} ${n}`.toLowerCase())) n++;
    const [width, height] = spec.size;
    const piece = clampInto({ id: nextId.current--, name: `${spec.label} ${n}`, kind, x: snap(room.width / 2 - width / 2), y: snap(room.height / 2 - height / 2), width, height, rise: 0, used: 0 }, room);
    setPieces((current) => [...current, piece]);
    setSelected(piece.id);
  };

  const at = (event: PointerEvent) => {
    const matrix = svg.current!.getScreenCTM()!.inverse();
    const point = new DOMPoint(event.clientX, event.clientY).matrixTransform(matrix);
    return { x: point.x, y: point.y };
  };

  const begin = (event: PointerEvent, piece: Piece, mode: Drag['mode']) => {
    event.stopPropagation();
    svg.current!.setPointerCapture(event.pointerId);
    drag.current = { mode, id: piece.id, from: at(event), start: piece };
    setSelected(piece.id);
  };

  const move = (event: PointerEvent) => {
    const d = drag.current;
    if (!d) return;
    const p = at(event);
    const dx = p.x - d.from.x;
    const dy = p.y - d.from.y;
    if (d.mode === 'move') {
      change(d.id, clampInto({ ...d.start, x: snap(d.start.x + dx), y: snap(d.start.y + dy) }, room));
    } else {
      change(d.id, {
        width: Math.min(Math.max(GRID, snap(d.start.width + dx)), room.width - d.start.x),
        height: Math.min(Math.max(GRID, snap(d.start.height + dy)), room.height - d.start.y),
      });
    }
  };

  const save = async () => {
    setBusy(true);
    setError(null);
    try {
      await onSave({
        width: room.width,
        height: room.height,
        zones: pieces.map(({ used: _used, id, ...rest }) => ({ ...rest, id: id > 0 ? id : null, name: rest.name.trim() })),
      });
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  };

  const cancel = () => {
    if (!dirty || window.confirm('Leave without saving your changes?')) onCancel();
  };

  const preview = useMemo<FloorPlan>(() => ({ width: room.width, height: room.height, zones: pieces }), [pieces, room]);
  const unit = Math.min(room.width, room.height) / 15;
  const handle = 14 / scale;

  return (
    <div className="grid grid-cols-1 gap-4 lg:grid-cols-2">
      <section className="flex flex-col gap-3">
        {error && <Banner icon="error">{error}</Banner>}

        <div className="flex flex-wrap gap-2" role="group" aria-label="Pieces to add">
          {KINDS.map((k) => (
            <button key={k.kind} type="button" onClick={() => add(k.kind)} className={`${button} flex items-center gap-2`}>
              <span className="h-3 w-3 rounded-sm" style={{ background: k.color }} />
              {k.label}
            </button>
          ))}
        </div>

        <svg
          ref={svg}
          viewBox={`0 0 ${room.width} ${room.height}`}
          className="w-full touch-none select-none rounded-[18px] bg-white"
          onPointerMove={move}
          onPointerUp={() => (drag.current = null)}
          onPointerCancel={() => (drag.current = null)}
          onPointerDown={() => setSelected(null)}
          role="application"
          aria-label="The room from above. Tap a piece to select it, drag to move it."
        >
          <defs>
            <pattern id="plan-grid" width={GRID} height={GRID} patternUnits="userSpaceOnUse">
              <path d={`M ${GRID} 0 L 0 0 0 ${GRID}`} fill="none" stroke="#ebe7de" strokeWidth={0.2} />
            </pattern>
          </defs>
          <rect width={room.width} height={room.height} fill="url(#plan-grid)" stroke="#cfc9bc" strokeWidth={0.6} />
          {pieces.map((p) => (
            <g key={p.id} onPointerDown={(event) => begin(event, p, 'move')} className="cursor-move">
              <rect
                x={p.x}
                y={p.y}
                width={p.width}
                height={p.height}
                rx={unit * 0.2}
                fill={colorOf(p.kind)}
                fillOpacity={p.kind === 'area' ? 0.7 : 1}
                stroke={p.id === selected ? 'var(--color-brand)' : '#6f6a5e'}
                strokeWidth={p.id === selected ? unit * 0.18 : 0.3}
              />
              <text x={p.x + p.width / 2} y={p.y + p.height / 2} fontSize={unit * 0.8} textAnchor="middle" dominantBaseline="middle" fill="#3f3b33" pointerEvents="none">
                {p.name}
              </text>
            </g>
          ))}
          {chosen && (
            <g onPointerDown={(event) => begin(event, chosen, 'resize')} className="cursor-nwse-resize">
              <circle cx={chosen.x + chosen.width} cy={chosen.y + chosen.height} r={handle * 2} fill="transparent" />
              <circle cx={chosen.x + chosen.width} cy={chosen.y + chosen.height} r={handle * 0.6} fill="white" stroke="var(--color-brand)" strokeWidth={handle * 0.25} />
            </g>
          )}
        </svg>

        {chosen ? (
          <div className="flex flex-wrap items-end gap-3 rounded-[18px] bg-white p-4">
            <label className="flex min-w-40 flex-1 flex-col gap-1 text-[12px] text-outline">
              Name
              <input value={chosen.name} maxLength={60} onChange={(event) => change(chosen.id, { name: event.target.value })} className={field} />
            </label>
            <label className="flex flex-col gap-1 text-[12px] text-outline">
              Kind
              <select value={chosen.kind} onChange={(event) => change(chosen.id, { kind: event.target.value as ZoneKind })} className={field}>
                {KINDS.map((k) => (
                  <option key={k.kind} value={k.kind}>
                    {k.label}
                  </option>
                ))}
              </select>
            </label>
            <label className="flex w-28 flex-col gap-1 text-[12px] text-outline">
              Height
              <input
                type="number"
                min={0}
                max={1000}
                inputMode="numeric"
                value={chosen.rise}
                onChange={(event) => change(chosen.id, { rise: Number(event.target.value) || 0 })}
                aria-label="Height in the 3D view (0 for the kind's usual)"
                className={`${field} tnum`}
              />
            </label>
            <button type="button" onClick={() => change(chosen.id, rotated(chosen, room))} className={button}>
              Rotate
            </button>
            <button
              type="button"
              disabled={chosen.used > 0}
              title={chosen.used > 0 ? `${chosen.used} product${chosen.used === 1 ? '' : 's'} sit here. Move them first.` : undefined}
              onClick={() => {
                setPieces((current) => current.filter((p) => p.id !== chosen.id));
                setSelected(null);
              }}
              className={`${button} text-error`}
            >
              Delete
            </button>
          </div>
        ) : (
          <p className="text-[13px] text-outline">Tap a piece above to add it, or tap one in the room to change it.</p>
        )}

        <div className="flex flex-wrap items-center gap-3">
          <label className="flex items-center gap-2 text-[13px] text-outline">
            Room
            <input type="number" min={20} max={2000} value={room.width} onChange={(event) => setRoom((r) => ({ ...r, width: Number(event.target.value) || r.width }))} aria-label="Room width" className={`${field} tnum w-24`} />
            ×
            <input type="number" min={20} max={2000} value={room.height} onChange={(event) => setRoom((r) => ({ ...r, height: Number(event.target.value) || r.height }))} aria-label="Room depth" className={`${field} tnum w-24`} />
          </label>
          <span className="flex-1" />
          <button type="button" onClick={cancel} className={button}>
            Cancel
          </button>
          <button type="button" disabled={busy || !dirty} onClick={() => void save()} className="h-12 rounded-xl bg-brand px-6 text-[14px] font-semibold text-white disabled:opacity-50">
            Save layout
          </button>
        </div>
      </section>

      <section className="h-[360px] lg:sticky lg:top-4 lg:h-[520px]">
        <Room3D plan={preview} litZoneId={selected} pin={null} />
      </section>
    </div>
  );
}
