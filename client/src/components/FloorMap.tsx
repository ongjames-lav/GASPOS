import type { MouseEvent } from 'react';
import type { FloorPlan } from '../types';

/** The branch floor plan with the fixture's zone lit and a pin on its bay. Plan units are the SVG's own. */
export function FloorMap({
  plan,
  zoneId,
  pin,
  onPick,
}: {
  plan: FloorPlan;
  zoneId: number | null;
  pin: { x: number; y: number } | null;
  /** Makes the map tappable: called with the tapped spot in plan units. */
  onPick?: (x: number, y: number) => void;
}) {
  if (!plan.width || !plan.height) return null;

  const pick = (event: MouseEvent<SVGSVGElement>) => {
    const svg = event.currentTarget;
    const matrix = svg.getScreenCTM();
    if (!onPick || !matrix) return;
    const point = new DOMPoint(event.clientX, event.clientY).matrixTransform(matrix.inverse());
    onPick(Math.round(Math.min(Math.max(point.x, 0), plan.width)), Math.round(Math.min(Math.max(point.y, 0), plan.height)));
  };

  // Sized off the plan so an imported plan of any scale reads like the 300×150 demo one.
  const unit = Math.min(plan.width, plan.height) / 15;
  const zoneName = plan.zones.find((zone) => zone.id === zoneId)?.name;

  return (
    <svg
      viewBox={`0 0 ${plan.width} ${plan.height}`}
      className={onPick ? 'w-full cursor-crosshair' : 'w-full'}
      onClick={onPick ? pick : undefined}
      role="img"
      aria-label={zoneName ? `Shop floor map, ${zoneName} highlighted` : 'Shop floor map'}
    >
      <rect
        x={1}
        y={1}
        width={plan.width - 2}
        height={plan.height - 2}
        rx={unit * 0.8}
        className="fill-white stroke-outline-variant"
      />
      {plan.zones.map((zone) => {
        const lit = zone.id === zoneId;
        return (
          <g key={zone.id}>
            <rect
              x={zone.x}
              y={zone.y}
              width={zone.width}
              height={zone.height}
              rx={unit * 0.4}
              strokeWidth={lit ? unit * 0.2 : 0}
              className={lit ? 'fill-brand-tint stroke-brand' : 'fill-surface-container'}
            />
            <text
              x={zone.x + zone.width / 2}
              // Near the top rather than centred: pins usually sit at the zone centre.
              y={zone.y + Math.min(zone.height / 2, unit * 1.5)}
              fontSize={unit}
              textAnchor="middle"
              dominantBaseline="middle"
              className={lit ? 'fill-brand font-bold' : 'fill-outline'}
            >
              {zone.name}
            </text>
          </g>
        );
      })}
      {pin && (
        <g>
          <circle cx={pin.x} cy={pin.y} r={unit * 0.8} className="fill-brand" />
          <circle cx={pin.x} cy={pin.y} r={unit * 0.3} className="fill-white" />
        </g>
      )}
    </svg>
  );
}
