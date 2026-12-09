import { useEffect, useState } from 'preact/hooks';
import { fill } from '../../lib/fill';

type Strings = Record<string, string>;
type State = 'checking' | 'confirmed' | 'pending' | 'expired' | 'unknown';

interface Props {
  t: Strings;
  retryHref: string;
}

const ATTEMPTS = 6;
const DELAY_MS = 2000;

/** Reads the status set by the Stripe webhook. It displays it, it never confirms anything. */
export default function PaymentStatus({ t, retryHref }: Props) {
  const [ref, setRef] = useState('');
  const [state, setState] = useState<State>('checking');

  useEffect(() => {
    const id = new URLSearchParams(location.search).get('ref') ?? '';
    setRef(id);
    if (!/^[a-z]{3}_[0-9a-z]{12}$/.test(id)) {
      setState('unknown');
      return;
    }
    let cancelled = false;
    (async () => {
      for (let i = 0; i < ATTEMPTS && !cancelled; i++) {
        try {
          const res = await fetch(`/api/suivi/${id}`, { cache: 'no-store' });
          if (res.status === 404) return setState('unknown');
          const { statut } = (await res.json()) as { statut: string };
          if (statut === 'confirmee' || statut === 'demandee') return setState('confirmed');
          if (statut === 'expiree' || statut === 'annulee' || statut === 'refusee') return setState('expired');
        } catch {
          // Network hiccup: try again.
        }
        await new Promise((r) => setTimeout(r, DELAY_MS));
      }
      if (!cancelled) setState('pending');
    })();
    return () => {
      cancelled = true;
    };
  }, []);

  return (
    <div class="flex flex-col gap-3" role="status" aria-live="polite">
      <p class="text-base leading-6">{t[`merci.${state}`]}</p>
      {state === 'expired' && (
        <a href={retryHref} class="btn-outline">
          {t['panier.title']}
        </a>
      )}
      {ref && state !== 'unknown' && <p class="text-sm text-muted">{fill(t['merci.ref'], { ref })}</p>}
    </div>
  );
}
