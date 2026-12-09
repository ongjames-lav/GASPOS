import type { ZoneKind } from '../types';

export interface Rect {
  x: number;
  y: number;
  width: number;
  height: number;
}

export interface Room {
  width: number;
  height: number;
}

/** The pieces a plan is made of: how each looks in 3D and the size a newly dropped one starts with (plan units). */
export const KINDS: { kind: ZoneKind; label: string; rise: number; color: string; size: [number, number] }[] = [
  { kind: 'shelf', label: 'Shelf', rise: 14, color: '#b08d57', size: [40, 8] },
  { kind: 'rack', label: 'Rack', rise: 18, color: '#7d8a99', size: [30, 10] },
  { kind: 'table', label: 'Table', rise: 8, color: '#c9a77c', size: [20, 12] },
  { kind: 'counter', label: 'Counter', rise: 10, color: '#8f6b4a', size: [40, 10] },
  { kind: 'wall', label: 'Wall', rise: 26, color: '#cfcac0', size: [60, 3] },
  { kind: 'area', label: 'Area', rise: 0.4, color: '#e2ded4', size: [40, 24] },
];

export const GRID = 5;

const kindOf = (kind: ZoneKind) => KINDS.find((k) => k.kind === kind) ?? KINDS[KINDS.length - 1];

export const colorOf = (kind: ZoneKind) => kindOf(kind).color;

/** How tall a piece stands: its own height, or its kind's usual one when that is 0. */
export const riseOf = (zone: { kind: ZoneKind; rise: number }) => (zone.rise > 0 ? zone.rise : kindOf(zone.kind).rise);

export const snap = (value: number, grid = GRID) => Math.round(value / grid) * grid;

/** The piece moved back inside the room (and made no bigger than it). */
export function clampInto<T extends Rect>(zone: T, room: Room): T {
  const width = Math.max(1, Math.min(zone.width, room.width));
  const height = Math.max(1, Math.min(zone.height, room.height));
  return { ...zone, width, height, x: Math.min(Math.max(zone.x, 0), room.width - width), y: Math.min(Math.max(zone.y, 0), room.height - height) };
}

/** Turned a quarter: width and depth swap about the centre, then it is brought back inside the room. */
export function rotated<T extends Rect>(zone: T, room: Room): T {
  const cx = zone.x + zone.width / 2;
  const cy = zone.y + zone.height / 2;
  return clampInto({ ...zone, width: zone.height, height: zone.width, x: Math.round(cx - zone.height / 2), y: Math.round(cy - zone.width / 2) }, room);
}

/** Where a piece sits in the 3D scene: plan across -> x, plan down -> z, how tall -> y. The centre and the size of its box. */
export function boxOf(zone: Rect & { kind: ZoneKind; rise: number }) {
  const rise = riseOf(zone);
  return { cx: zone.x + zone.width / 2, cy: rise / 2, cz: zone.y + zone.height / 2, w: zone.width, h: rise, d: zone.height };
}
