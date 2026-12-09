import { useEffect, useRef, useState } from 'react';
import * as THREE from 'three';
import { OrbitControls } from 'three/examples/jsm/controls/OrbitControls.js';
import { FloorMap } from '../components/FloorMap';
import type { FloorPlan } from '../types';
import { boxOf, colorOf, riseOf } from './geometry';

const DEFAULT_ROOM = { width: 300, height: 150 };

/** A text label as a sprite that always faces the camera. */
function label(text: string, bold: boolean, color: string) {
  const canvas = document.createElement('canvas');
  canvas.width = 256;
  canvas.height = 64;
  const g = canvas.getContext('2d')!;
  g.font = `${bold ? '700' : '500'} 28px Inter, sans-serif`;
  g.textAlign = 'center';
  g.textBaseline = 'middle';
  g.fillStyle = color;
  g.fillText(text.length > 18 ? `${text.slice(0, 17)}…` : text, 128, 32);
  const sprite = new THREE.Sprite(new THREE.SpriteMaterial({ map: new THREE.CanvasTexture(canvas), transparent: true, depthTest: false }));
  sprite.scale.set(24, 6, 1);
  sprite.renderOrder = 10;
  return sprite;
}

function disposeAll(group: THREE.Object3D) {
  group.traverse((object) => {
    const mesh = object as THREE.Mesh;
    mesh.geometry?.dispose();
    const materials = Array.isArray(mesh.material) ? mesh.material : mesh.material ? [mesh.material] : [];
    materials.forEach((material) => {
      (material as THREE.SpriteMaterial).map?.dispose();
      material.dispose();
    });
  });
  group.clear();
}

const brand = () => getComputedStyle(document.documentElement).getPropertyValue('--color-brand').trim() || '#0F6B3A';

/**
 * The room in 3D: drag to look around, pinch or scroll to zoom. The piece with `litZoneId` is lit and `pin` drops a marker.
 * Without WebGL it shows the flat map instead.
 */
export function Room3D({ plan, litZoneId, pin }: { plan: FloorPlan; litZoneId: number | null; pin: { x: number; y: number } | null }) {
  const host = useRef<HTMLDivElement>(null);
  const scene = useRef<{ content: THREE.Group; frame: (room: { width: number; height: number }) => void } | null>(null);
  const [failed, setFailed] = useState(false);
  const framedFor = useRef('');
  const room = plan.width > 0 && plan.height > 0 ? { width: plan.width, height: plan.height } : DEFAULT_ROOM;

  // The renderer lives as long as the component; the contents are rebuilt when the plan changes.
  useEffect(() => {
    const element = host.current;
    if (!element) return;
    let renderer: THREE.WebGLRenderer;
    try {
      renderer = new THREE.WebGLRenderer({ antialias: true });
    } catch {
      setFailed(true);
      return;
    }
    renderer.setPixelRatio(Math.min(window.devicePixelRatio, 2));
    renderer.setClearColor(0xf6f3ee);
    element.appendChild(renderer.domElement);
    renderer.domElement.className = 'block h-full w-full touch-none';
    renderer.domElement.addEventListener('webglcontextlost', () => setFailed(true));

    const camera = new THREE.PerspectiveCamera(40, 1, 1, 5000);
    const controls = new OrbitControls(camera, renderer.domElement);
    controls.enableDamping = true;
    controls.maxPolarAngle = Math.PI / 2.05;

    const world = new THREE.Scene();
    world.add(new THREE.HemisphereLight(0xffffff, 0xb9b3a6, 1.6));
    const sun = new THREE.DirectionalLight(0xffffff, 1.4);
    sun.position.set(120, 260, 90);
    world.add(sun);
    const content = new THREE.Group();
    world.add(content);

    const resize = () => {
      const { clientWidth: w, clientHeight: h } = element;
      if (w === 0 || h === 0) return;
      renderer.setSize(w, h, false);
      camera.aspect = w / h;
      camera.updateProjectionMatrix();
    };
    const observer = new ResizeObserver(resize);
    observer.observe(element);
    resize();

    // Looks at the room from the front and above; only when the room's size changes, not at every edit.
    const frame = (size: { width: number; height: number }) => {
      const reach = Math.max(size.width, size.height);
      controls.target.set(size.width / 2, 0, size.height / 2);
      camera.position.set(size.width / 2, reach * 0.75, size.height / 2 + reach * 0.85);
      camera.near = reach / 100;
      camera.far = reach * 20;
      camera.updateProjectionMatrix();
      controls.update();
    };
    scene.current = { content, frame };

    // shortcut: always-on render loop (the damping needs it), switch to render-on-demand if tablets run warm.
    let raf = 0;
    const loop = () => {
      raf = requestAnimationFrame(loop);
      controls.update();
      renderer.render(world, camera);
    };
    loop();

    return () => {
      cancelAnimationFrame(raf);
      observer.disconnect();
      controls.dispose();
      disposeAll(content);
      renderer.dispose();
      renderer.domElement.remove();
      scene.current = null;
      framedFor.current = ''; // a new renderer has to be aimed again
    };
  }, []);

  useEffect(() => {
    const current = scene.current;
    if (!current) return;
    const { content, frame } = current;
    disposeAll(content);
    const lit = brand();

    const floor = new THREE.Mesh(new THREE.PlaneGeometry(room.width, room.height), new THREE.MeshStandardMaterial({ color: 0xffffff }));
    floor.rotation.x = -Math.PI / 2;
    floor.position.set(room.width / 2, 0, room.height / 2);
    content.add(floor);
    // A grid of exactly the room's size (GridHelper is square), one line every 5 units.
    const lines: number[] = [];
    for (let x = 0; x <= room.width; x += 5) lines.push(x, 0.05, 0, x, 0.05, room.height);
    for (let z = 0; z <= room.height; z += 5) lines.push(0, 0.05, z, room.width, 0.05, z);
    const gridGeometry = new THREE.BufferGeometry();
    gridGeometry.setAttribute('position', new THREE.Float32BufferAttribute(lines, 3));
    content.add(new THREE.LineSegments(gridGeometry, new THREE.LineBasicMaterial({ color: 0xe3dfd4 })));
    const reach = Math.max(room.width, room.height);

    for (const zone of plan.zones) {
      const box = boxOf(zone);
      const isLit = zone.id === litZoneId;
      const flat = zone.kind === 'area';
      const mesh = new THREE.Mesh(
        new THREE.BoxGeometry(box.w, box.h, box.d),
        new THREE.MeshStandardMaterial({ color: isLit ? lit : colorOf(zone.kind), transparent: flat, opacity: flat ? 0.7 : 1 }),
      );
      mesh.position.set(box.cx, box.cy, box.cz);
      content.add(mesh);
      const edges = new THREE.LineSegments(new THREE.EdgesGeometry(mesh.geometry), new THREE.LineBasicMaterial({ color: isLit ? lit : 0x6f6a5e }));
      edges.position.copy(mesh.position);
      content.add(edges);

      const tag = label(zone.name, isLit, isLit ? lit : '#4b473f');
      tag.scale.set(reach * 0.1, reach * 0.025, 1);
      tag.position.set(box.cx, box.h + reach * 0.02, box.cz);
      content.add(tag);
    }

    if (pin) {
      const under = plan.zones.find((z) => pin.x >= z.x && pin.x <= z.x + z.width && pin.y >= z.y && pin.y <= z.y + z.height);
      const top = under ? riseOf(under) : 0;
      const marker = new THREE.Mesh(new THREE.ConeGeometry(reach * 0.01, reach * 0.03, 16), new THREE.MeshStandardMaterial({ color: lit, emissive: lit, emissiveIntensity: 0.4 }));
      marker.rotation.x = Math.PI;
      marker.position.set(pin.x, top + reach * 0.02, pin.y);
      content.add(marker);
    }

    const key = `${room.width}x${room.height}`;
    if (framedFor.current !== key) {
      framedFor.current = key;
      frame(room);
    }
  }, [plan, litZoneId, pin, room.width, room.height]);

  if (failed) return <FloorMap plan={{ ...plan, ...room }} zoneId={litZoneId} pin={pin} />;
  return <div ref={host} className="h-full min-h-[320px] w-full overflow-hidden rounded-[18px] bg-surface-container" role="img" aria-label="The stock room in 3D" />;
}
