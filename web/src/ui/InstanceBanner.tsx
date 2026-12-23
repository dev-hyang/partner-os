import { useEffect, useState } from 'react';

type Instance = 'demo' | 'work';

const TEXT: Record<Instance, string> = {
  demo: 'Demo instance: synthetic data only. It can be reset at any time.',
  work: 'Work instance: real data. Keep it on this laptop.',
};

/** Which instance this is, on every page and before sign-in (ADR-0011 §5). Every response names it, even an unhealthy one. */
export function InstanceBanner() {
  const [instance, setInstance] = useState<Instance | null>(null);
  useEffect(() => {
    let live = true;
    fetch('/health', { credentials: 'same-origin' })
      .then((response) => {
        const name = response.headers.get('X-PartnerOs-Instance');
        if (live && (name === 'demo' || name === 'work')) setInstance(name);
      })
      .catch(() => undefined);
    return () => { live = false; };
  }, []);

  return instance && <p className={`instance ${instance}`} role="note" aria-label="Instance">{TEXT[instance]}</p>;
}
