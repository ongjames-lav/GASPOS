import { assetUrl } from '../paths';
import { useEffect, useState } from 'react';

/**
 * Ambient scenes the docked tablet (and the counter's customer display) rotate through — real
 * ilaw atbp. installations, from the brand's own site (ilawatbp.com), not stock photography.
 */
export const SCENES = [
  { src: assetUrl('img/showroom-lobby.jpg'), alt: 'A fibre-optic ceiling installation above a hotel lobby' },
  { src: assetUrl('img/custom-lighting.jpg'), alt: 'Custom crystal chandeliers over a glass-roofed dining room' },
  { src: assetUrl('img/living-room.jpg'), alt: 'Recessed and pendant lighting in a modern living room' },
  { src: assetUrl('img/showroom-display.jpg'), alt: 'Pendant fixtures on display at an ilaw atbp. showroom' },
  { src: assetUrl('img/dining-room.jpg'), alt: 'A linear pendant fixture over a dining table' },
  { src: assetUrl('img/pendant-lifestyle.jpg'), alt: 'A cluster of glass globe pendants above a bright living room' },
];

/** Rotates through SCENES every 7s; returns the current index. */
export function useAmbientScene(): number {
  const [scene, setScene] = useState(0);

  useEffect(() => {
    const rotation = window.setInterval(() => setScene((index) => (index + 1) % SCENES.length), 7000);
    return () => window.clearInterval(rotation);
  }, []);

  return scene;
}

/** Full-bleed rotating background images with a gradient for overlay text to sit on. */
export function AmbientImages({ scene }: { scene: number }) {
  return (
    <>
      {SCENES.map((image, index) => (
        <img
          key={image.src}
          src={image.src}
          alt={image.alt}
          aria-hidden={index !== scene}
          className={`absolute inset-0 h-full w-full object-cover transition-opacity duration-1000 ${
            index === scene ? 'opacity-100' : 'opacity-0'
          }`}
        />
      ))}

      <div className="pointer-events-none absolute inset-0 bg-gradient-to-t from-black/90 via-black/55 via-45% to-transparent" />
      <div className="pointer-events-none absolute inset-x-0 top-0 h-28 bg-gradient-to-b from-black/35 to-transparent" />
    </>
  );
}

/** The thin segment indicator marking which scene is showing. */
export function SceneDots({ scene }: { scene: number }) {
  return (
    <div className="flex items-center gap-2" aria-hidden="true">
      {SCENES.map((image, index) => (
        <span
          key={image.src}
          className={`h-0.5 w-8 transition-colors duration-300 ${index === scene ? 'bg-white' : 'bg-white/30'}`}
        />
      ))}
    </div>
  );
}
