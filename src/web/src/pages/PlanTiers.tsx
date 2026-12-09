import { useEffect, useMemo, useState, type ReactNode } from 'react';
import { Navigate, useNavigate, useParams } from 'react-router-dom';
import { PartToggle } from '../components/PartToggle';
import { TierComparison } from '../components/TierComparison';
import type { PackageDetailData } from './PackageDetail';
import { formatMoney } from './Packages';
import { LoadFailed, defaultPlanConfigureApi, type ConfigContext, type Draft, type PlanConfigureApi, useConfigure } from './PlanConfigure';
import { LoadingState, UnauthorizedError, authHeaders } from './Profile';

/** Money as returned by the pricing API: minor units are authoritative. */
export interface Money {
  amount: number;
  minor: number;
  currency: string;
}

export interface QuotePart {
  kind: 'INTERIOR' | 'EXTERIOR';
  base: Money;
  includedRooms?: number;
  extraRooms?: number;
  extraRoomsTotal?: Money;
  optionalAreas?: { areaId: string; name: string; price: Money }[];
  total: Money;
}

export interface QuoteAddOnLine {
  addOnId: string;
  name: string;
  qty: number;
  unitPrice: Money;
  total: Money;
}

export interface QuoteLineData {
  package: string;
  tier: string;
  parts: QuotePart[];
  addOns: QuoteAddOnLine[];
  subtotal: Money;
}

/** The server quote (`POST /pricing/quote`); the UI only displays these figures (AC-043). */
export interface QuoteData {
  quoteId: string;
  currency: string;
  configVersion: string;
  lines: QuoteLineData[];
  totalDue: Money;
}

export interface QuoteLineBody {
  packageId: string;
  scope: 'INTERIOR' | 'EXTERIOR' | 'BOTH';
  tierId: string;
  rooms: number | null;
  roomTypes: string[];
  areas: string[];
  addOns: { addOnId: string; qty: number }[];
}

export type QuoteOutcome =
  | { status: 'ok'; quote: QuoteData }
  | { status: 'rejected'; code: string; message: string }
  | { status: 'invalid'; message: string };

export interface QuoteApi {
  quote: (line: QuoteLineBody) => Promise<QuoteOutcome>;
}

export const defaultQuoteApi: QuoteApi = {
  async quote(line) {
    const res = await fetch('/api/v1/pricing/quote', {
      method: 'POST',
      headers: authHeaders({ 'Content-Type': 'application/json' }),
      body: JSON.stringify({ lines: [line] }),
    });
    if (res.status === 401) throw new UnauthorizedError();
    if (res.ok) return { status: 'ok', quote: (await res.json()) as QuoteData };
    const b = (await res.json().catch(() => ({}))) as { code?: string; message?: string; errors?: Record<string, string> };
    if (res.status === 400) return { status: 'invalid', message: Object.values(b.errors ?? {})[0] ?? 'Check your selection.' };
    if (res.status === 422) return { status: 'rejected', code: b.code ?? 'REJECTED', message: b.message ?? 'We could not price that selection.' };
    throw new Error('Could not price the selection');
  },
};

const picksKey = (lineId: string) => `spark.addons.${lineId}`;

/** Add-on choices of a plan line (add-on id to quantity), kept for the session until the price summary stores them. */
export function readAddOnPicks(lineId: string): Record<string, number> {
  try {
    const raw = JSON.parse(sessionStorage.getItem(picksKey(lineId)) ?? '{}') as Record<string, unknown>;
    return Object.fromEntries(Object.entries(raw).filter(([, q]) => typeof q === 'number' && Number.isInteger(q) && q > 0)) as Record<string, number>;
  } catch {
    return {};
  }
}

export function writeAddOnPicks(lineId: string, picks: Record<string, number>): void {
  sessionStorage.setItem(picksKey(lineId), JSON.stringify(picks));
}

const PART_TO_SCOPE = { int: 'INTERIOR', ext: 'EXTERIOR', both: 'BOTH' } as const;

/** Request body for the quote of the current draft; `null` while no part is chosen (nothing to price). */
export function quoteBody(packageId: string, draft: Draft, picks: Record<string, number>): QuoteLineBody | null {
  if (draft.part === '') return null;
  const interior = draft.part === 'int' || draft.part === 'both';
  const exterior = draft.part === 'ext' || draft.part === 'both';
  return {
    packageId,
    scope: PART_TO_SCOPE[draft.part],
    tierId: draft.tierId,
    rooms: interior ? draft.rooms : null,
    roomTypes: interior ? draft.roomTypeIds : [],
    areas: exterior ? draft.optionalAreaIds : [],
    addOns: Object.entries(picks).filter(([, qty]) => qty > 0).map(([addOnId, qty]) => ({ addOnId, qty })),
  };
}

export interface LiveQuote {
  status: 'idle' | 'loading' | 'ready' | 'error';
  /** The latest server quote; kept while a new one is being calculated. */
  quote: QuoteData | null;
  /** Server message when the last selection was rejected (for example an add-on above its maximum). */
  problem: string | null;
  signedOut: boolean;
  retry: () => void;
}

/** Recomputes the price on the server whenever the part, rooms, room types, areas, tier or add-ons change (AC-042). */
export function useLiveQuote(api: QuoteApi, ctx: ConfigContext | null, draft: Draft | null, picks: Record<string, number>): LiveQuote {
  const [state, setState] = useState<{ key: string; failed: boolean; quote: QuoteData | null; problem: string | null; signedOut: boolean }>({ key: '', failed: false, quote: null, problem: null, signedOut: false });
  const [attempt, setAttempt] = useState(0);
  const packageId = ctx?.detail.id ?? '';
  const key = useMemo(() => {
    const body = draft && packageId ? quoteBody(packageId, draft, picks) : null;
    return body ? JSON.stringify(body) : '';
  }, [draft, packageId, picks]);

  useEffect(() => {
    if (!key) return;
    let cancelled = false;
    api.quote(JSON.parse(key) as QuoteLineBody).then(
      (r) => {
        if (cancelled) return;
        if (r.status === 'ok') setState({ key, failed: false, quote: r.quote, problem: null, signedOut: false });
        else setState((s) => ({ ...s, key, failed: false, problem: r.message }));
      },
      (e: unknown) => {
        if (cancelled) return;
        if (e instanceof UnauthorizedError) setState((s) => ({ ...s, key, signedOut: true }));
        else setState((s) => ({ ...s, key, failed: true }));
      },
    );
    return () => {
      cancelled = true;
    };
  }, [api, key, attempt]);

  // "loading" is derived: the request for the current key has not answered yet.
  const answered = state.key === key;
  const status: LiveQuote['status'] = !key ? 'idle' : !answered ? 'loading' : state.failed ? 'error' : 'ready';
  const retry = () => {
    setState((s) => ({ ...s, key: '' }));
    setAttempt((n) => n + 1);
  };
  return { status, quote: state.quote, problem: key && answered ? state.problem : null, signedOut: state.signedOut, retry };
}

/** Live price from the server quote: interior, extra rooms, exterior, each add-on as its own line, and the total before discounts. */
export function QuotePanel({ detail, live, children }: { detail: PackageDetailData; live: LiveQuote; children?: ReactNode }) {
  const line = live.quote?.lines[0];
  const interior = line?.parts.find((p) => p.kind === 'INTERIOR');
  const exterior = line?.parts.find((p) => p.kind === 'EXTERIOR');
  const total = live.quote ? formatMoney(live.quote.totalDue.minor) : formatMoney(0);

  return (
    <aside className="card" aria-label="Live price" aria-busy={live.status === 'loading'}>
      <h2>Your package</h2>
      {live.status === 'error' && (
        <div className="alert error" role="alert">
          <div>
            <strong>We could not calculate the price.</strong>{' '}
            <button type="button" className="btn small secondary" onClick={live.retry}>Try again</button>
          </div>
        </div>
      )}
      {live.problem && (
        <div className="alert error" role="alert">
          <div>{live.problem}</div>
        </div>
      )}
      <dl className="kv">
        <dt>Package</dt>
        <dd>{detail.name}</dd>
        {interior && (
          <>
            <dt>Interior part ({interior.includedRooms} rooms included)</dt>
            <dd>{formatMoney(interior.base.minor)}</dd>
            <dt>Extra rooms ({interior.extraRooms ?? 0})</dt>
            <dd>{formatMoney(interior.extraRoomsTotal?.minor ?? 0)}</dd>
          </>
        )}
        {exterior && (
          <>
            <dt>Exterior part</dt>
            <dd>{formatMoney(exterior.total.minor)}</dd>
          </>
        )}
        {line && line.addOns.length === 0 && (
          <>
            <dt>Add-ons</dt>
            <dd>{formatMoney(0)}</dd>
          </>
        )}
        {line?.addOns.map((a) => (
          <div key={a.addOnId} className="addon-line" style={{ display: 'contents' }}>
            <dt>Add-on: {a.name} x {a.qty}</dt>
            <dd>{formatMoney(a.total.minor)}</dd>
          </div>
        ))}
      </dl>
      <p className="row between">
        <strong>Total before discounts</strong>
        <strong className="price">{total}</strong>
      </p>
      <p className="visually-hidden" role="status" aria-live="polite">{live.quote ? `Total before discounts ${total}` : ''}</p>
      <p className="small muted">Discounts, tax and loyalty are applied on the price summary.</p>
      {children}
    </aside>
  );
}

/** SCR-015 Service tier: compare items per tier and see the server-calculated price change (states: default, loading). AC-040, AC-042, AC-043. */
export function PlanTiers({ api = defaultPlanConfigureApi, quoteApi = defaultQuoteApi }: { api?: PlanConfigureApi; quoteApi?: QuoteApi }) {
  const { lineId = '' } = useParams();
  const s = useConfigure(api);
  const picks = useMemo(() => readAddOnPicks(lineId), [lineId]);
  const live = useLiveQuote(quoteApi, s.ctx, s.draft, picks);
  const navigate = useNavigate();

  if (s.signedOut || live.signedOut) return <Navigate to="/signin" replace />;
  if (s.view === 'loading') return <LoadingState label="Service tier: loading state" text="Loading tiers..." />;
  if (s.view === 'error' || !s.ctx || !s.draft) return <LoadFailed label="Service tier: error state" retry={s.retry} />;

  const { detail, line } = s.ctx;
  const draft = s.draft;

  async function next() {
    if (await s.save()) navigate(`/plan-builder/${line.id}/addons`);
  }

  return (
    <section aria-label="Service tier: default state">
      <h1>Compare service tiers</h1>
      {s.notice && (
        <div className={s.notice.kind === 'error' ? 'alert error' : 'alert info'} role={s.notice.kind === 'error' ? 'alert' : 'status'}>
          <div><strong>{s.notice.title}</strong> {s.notice.text}</div>
        </div>
      )}
      {s.partMissing && (
        <div className="alert error" role="alert" id="part-error">
          <div><strong>Choose at least one part.</strong> Select interior, exterior or both to continue.</div>
        </div>
      )}
      <div className="layout-2">
        <div className="stack">
          <TierComparison detail={detail} tierId={draft.tierId} onChange={(tierId) => s.patch({ tierId })} />
          <PartToggle value={draft.part} invalid={s.partMissing} describedBy={s.partMissing ? 'part-error' : undefined} onChange={(part) => s.patch({ part })} />
        </div>
        <QuotePanel detail={detail} live={live}>
          <button type="button" className="btn" disabled={s.busy || draft.part === ''} onClick={() => void next()}>Continue to add-ons</button>
        </QuotePanel>
      </div>
    </section>
  );
}
