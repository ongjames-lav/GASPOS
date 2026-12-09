import { useEffect, useRef, useState } from 'react';
import L from 'leaflet';
import 'leaflet/dist/leaflet.css';
import iconUrl from 'leaflet/dist/images/marker-icon.png';
import iconRetinaUrl from 'leaflet/dist/images/marker-icon-2x.png';
import shadowUrl from 'leaflet/dist/images/marker-shadow.png';
import { api, errorMessage } from '../api';
import { Banner, Icon } from './ui';

export interface GeoValue {
  enabled: boolean;
  lat: number | null;
  lng: number | null;
  radius: number;
}

const PIN = L.icon({ iconUrl, iconRetinaUrl, shadowUrl, iconSize: [25, 41], iconAnchor: [12, 41], shadowSize: [41, 41] });
/** Where the map opens before anything is pinned: Metro Manila. */
const MANILA: [number, number] = [14.5995, 120.9842];
export const MIN_RADIUS = 50;
export const MAX_RADIUS = 2000;

/**
 * Sets a branch's sign-in area: search an address (or click the map, or drag the pin, or use this device's position) and choose a
 * radius, drawn as a circle. Staff outside it cannot sign in. Map tiles and address search are OpenStreetMap's.
 */
export default function GeoPicker({ value, onChange }: { value: GeoValue; onChange: (change: Partial<GeoValue>) => void }) {
  const holder = useRef<HTMLDivElement>(null);
  const map = useRef<L.Map | null>(null);
  const marker = useRef<L.Marker | null>(null);
  const circle = useRef<L.Circle | null>(null);
  const fitted = useRef<number | null>(null);
  const change = useRef(onChange);
  change.current = onChange;

  const [query, setQuery] = useState('');
  const [places, setPlaces] = useState<{ label: string; lat: number; lng: number }[]>([]);
  const [searching, setSearching] = useState(false);
  const [message, setMessage] = useState<string | null>(null);

  // The map, once: a click or a drag of the pin moves the centre.
  useEffect(() => {
    if (!holder.current) return;
    const m = L.map(holder.current, { center: value.lat != null && value.lng != null ? [value.lat, value.lng] : MANILA, zoom: value.lat != null ? 17 : 11 });
    L.tileLayer('https://tile.openstreetmap.org/{z}/{x}/{y}.png', {
      maxZoom: 19,
      attribution: '&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a> contributors',
    }).addTo(m);
    m.on('click', (event: L.LeafletMouseEvent) => change.current({ lat: event.latlng.lat, lng: event.latlng.lng }));
    map.current = m;
    return () => {
      m.remove();
      map.current = null;
      marker.current = null;
      circle.current = null;
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  // The pin and the circle follow the value.
  useEffect(() => {
    const m = map.current;
    if (!m) return;
    if (value.lat == null || value.lng == null) {
      marker.current?.remove();
      circle.current?.remove();
      marker.current = null;
      circle.current = null;
      return;
    }
    const at: [number, number] = [value.lat, value.lng];
    if (!marker.current) {
      marker.current = L.marker(at, { icon: PIN, draggable: true }).addTo(m);
      marker.current.on('dragend', () => {
        const p = marker.current!.getLatLng();
        change.current({ lat: p.lat, lng: p.lng });
      });
    } else marker.current.setLatLng(at);
    if (!circle.current) circle.current = L.circle(at, { radius: value.radius, color: '#0F6B3A', fillColor: '#0F6B3A', fillOpacity: 0.15, weight: 2 }).addTo(m);
    else circle.current.setLatLng(at).setRadius(value.radius);
    // A new radius shows the whole circle.
    if (fitted.current !== value.radius) {
      fitted.current = value.radius;
      m.fitBounds(L.latLng(at).toBounds(value.radius * 2), { padding: [16, 16], maxZoom: 18 });
    }
  }, [value.lat, value.lng, value.radius]);

  const show = (lat: number, lng: number) => {
    onChange({ lat, lng });
    map.current?.fitBounds(L.latLng(lat, lng).toBounds(value.radius * 2), { padding: [16, 16], maxZoom: 18 });
  };

  const search = async () => {
    setSearching(true);
    setMessage(null);
    setPlaces([]);
    try {
      const found = await api.geocode(query);
      setPlaces(found);
      if (found.length === 0) setMessage('Nothing found. Try a street and city, or click the map.');
    } catch (caught) {
      setMessage(errorMessage(caught));
    } finally {
      setSearching(false);
    }
  };

  const here = () => {
    setMessage(null);
    if (!navigator.geolocation) return setMessage('This browser cannot give a location.');
    navigator.geolocation.getCurrentPosition(
      (p) => show(p.coords.latitude, p.coords.longitude),
      () => setMessage('Location is blocked. Allow it for this site, or search an address.'),
      { enableHighAccuracy: true, timeout: 10_000 },
    );
  };

  const radius = (next: number) => onChange({ radius: Math.min(MAX_RADIUS, Math.max(MIN_RADIUS, Math.round(next) || MIN_RADIUS)) });
  const field = 'h-11 rounded-xl border border-outline-variant bg-white px-3 text-[14px] text-on-surface outline-none focus:border-brand';

  return (
    <div className="flex flex-col gap-3">
      <label className="flex h-11 items-center justify-between text-[14px] font-medium text-on-surface">
        Only allow sign-in inside this area
        <input type="checkbox" checked={value.enabled} onChange={(e) => onChange({ enabled: e.target.checked })} className="h-5 w-5 accent-brand" />
      </label>

      <div className={`flex flex-col gap-3 ${value.enabled ? '' : 'opacity-60'}`}>
        <form
          className="flex gap-2"
          onSubmit={(event) => {
            event.preventDefault();
            if (query.trim().length >= 3) void search();
          }}
        >
          <input value={query} onChange={(e) => setQuery(e.target.value)} placeholder="Search an address, e.g. 5th Ave, BGC, Taguig" aria-label="Search an address" className={`${field} min-w-0 flex-1`} />
          <button type="submit" disabled={searching || query.trim().length < 3} className="flex h-11 items-center gap-1.5 rounded-xl bg-brand px-4 text-[13px] font-semibold text-white disabled:opacity-50">
            <Icon name="search" className="text-[18px]" />
            Search
          </button>
          <button type="button" onClick={here} className="flex h-11 items-center gap-1.5 rounded-xl bg-surface-container-low px-3 text-[13px] font-medium text-on-surface hover:bg-surface-container" title="Use this device's position">
            <Icon name="my_location" className="text-[18px]" />
            Here
          </button>
        </form>
        {message && <Banner icon="info">{message}</Banner>}
        {places.length > 0 && (
          <ul className="flex max-h-40 flex-col overflow-y-auto rounded-xl border border-outline-variant/60">
            {places.map((p) => (
              <li key={`${p.lat},${p.lng}`}>
                <button
                  type="button"
                  onClick={() => {
                    show(p.lat, p.lng);
                    setPlaces([]);
                  }}
                  className="w-full px-3 py-2 text-left text-[13px] text-on-surface hover:bg-surface-container-low"
                >
                  {p.label}
                </button>
              </li>
            ))}
          </ul>
        )}

        <div ref={holder} className="z-0 h-[320px] w-full overflow-hidden rounded-xl border border-outline-variant/60" />

        <div className="flex items-center gap-3">
          <span className="text-[13px] font-medium text-on-surface">Radius</span>
          <input type="range" min={MIN_RADIUS} max={MAX_RADIUS} step={10} value={value.radius} onChange={(e) => radius(Number(e.target.value))} aria-label="Radius in metres" className="min-w-0 flex-1 accent-brand" />
          <input type="number" min={MIN_RADIUS} max={MAX_RADIUS} step={10} value={value.radius} onChange={(e) => radius(Number(e.target.value))} aria-label="Radius in metres, number" className={`${field} tnum w-24`} />
          <span className="text-[13px] text-outline">m</span>
        </div>
        <p className="text-[12px] text-outline">
          {value.lat == null ? 'Click the map or search an address to place the pin.' : 'Drag the pin or click the map to move it.'} GPS can be off by tens of metres indoors, so keep the radius at 100 m or more. Staff
          outside the circle cannot sign in; admins always can.
        </p>
      </div>
    </div>
  );
}
