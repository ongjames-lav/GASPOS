import { useNavigate } from 'react-router-dom';
import { Icon } from '../components/ui';
import { AmbientImages, SceneDots, useAmbientScene } from '../components/AmbientCarousel';
import { useAuth, useTabletBranch } from '../state/auth';
import { useSettings } from '../state/settings';
import { useEffect, useState } from 'react';

export function Landing() {
  const navigate = useNavigate();
  const { associate } = useAuth();
  const { settings } = useSettings();
  const branch = useTabletBranch();
  const scene = useAmbientScene();
  const [clock, setClock] = useState(() => new Date());

  useEffect(() => {
    const ticker = window.setInterval(() => setClock(new Date()), 30_000);
    return () => window.clearInterval(ticker);
  }, []);

  const start = () => navigate(associate ? '/catalog' : '/signin');

  return (
    <div className="relative h-full w-full overflow-hidden bg-[#121212] text-white">
      <AmbientImages scene={scene} />

      <div className="absolute top-8 right-10 z-10 flex items-center gap-3 text-[12px] font-medium tracking-wide text-white/75">
        <time className="tnum" dateTime={clock.toISOString()}>
          {clock.toLocaleTimeString('en-PH', { hour: '2-digit', minute: '2-digit', hour12: true })}
        </time>
      </div>

      <div className="absolute inset-x-0 bottom-0 z-20 flex flex-col items-center justify-end px-8 pb-12">
        <div className="mb-7">
          <SceneDots scene={scene} />
        </div>

        <div className="mb-8 max-w-lg text-center">
          <h1 className="mb-2.5 font-serif text-5xl tracking-tight text-white drop-shadow-md md:text-6xl">
            {settings.businessName}
          </h1>
          <p className="text-lg font-light tracking-wide text-white/85 drop-shadow-sm md:text-xl">
            Light for every room
          </p>
        </div>

        <div className="mb-9 flex w-full justify-center">
          <button
            type="button"
            onClick={start}
            aria-label="Start showroom consultation"
            className="group flex h-16 w-80 max-w-xs items-center justify-center gap-3 rounded-full bg-brand shadow-lg shadow-black/40 transition-all duration-200 hover:bg-brand-hover active:scale-[0.98]"
          >
            <span className="text-xl font-medium tracking-wide text-white">Start</span>
            <Icon
              name="arrow_forward"
              className="text-[20px] text-white/90 transition-transform duration-200 group-hover:translate-x-1"
            />
          </button>
        </div>

        {branch && (
          <div className="flex items-center gap-2 border-t border-white/10 pt-4 text-[12px] tracking-wider text-white/75">
            <Icon name="location_on" className="text-[16px]" />
            {branch.name}
          </div>
        )}
      </div>
    </div>
  );
}
