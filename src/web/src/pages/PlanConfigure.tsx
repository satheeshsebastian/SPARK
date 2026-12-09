import { useCallback, useEffect, useState } from 'react';
import { Link, Navigate, useNavigate, useParams } from 'react-router-dom';
import { PartToggle, type PartChoice } from '../components/PartToggle';
import { PackageDetailData, defaultPackageDetailApi } from './PackageDetail';
import { formatMoney } from './Packages';
import { PlanLineData, currentPlanId, defaultPlanBuilderApi } from './PlanBuilder';
import { LoadingState, UnauthorizedError, authHeaders, sessionCredential } from './Profile';

export type ScopeName = 'INTERIOR' | 'EXTERIOR' | 'BOTH';

/** The configuration stored on a plan line (AC-035..AC-039). */
export interface ConfigData {
  scope: ScopeName;
  tierId: string | null;
  rooms: number | null;
  roomTypeIds: string[];
  areaIds: string[];
}

export interface ConfigContext {
  line: PlanLineData;
  detail: PackageDetailData;
  configuration: ConfigData | null;
}

export interface SaveBody {
  scope: ScopeName | '';
  tierId: string | null;
  rooms: number | null;
  roomTypeIds: string[];
  areaIds: string[];
}

export type SaveOutcome =
  | { status: 'ok' }
  | { status: 'rejected'; code: string; message: string }
  | { status: 'invalid'; errors: Record<string, string> };

export interface PlanConfigureApi {
  /** `null` when the line does not exist or its package is no longer available. */
  load: (planId: string, lineId: string) => Promise<ConfigContext | null>;
  save: (planId: string, lineId: string, body: SaveBody) => Promise<SaveOutcome>;
}

const configUrl = (planId: string, lineId: string) =>
  `/api/v1/me/plans/${encodeURIComponent(planId)}/lines/${encodeURIComponent(lineId)}/configuration`;

export const defaultPlanConfigureApi: PlanConfigureApi = {
  async load(planId, lineId) {
    const lines = await defaultPlanBuilderApi.listLines(planId);
    const line = lines.find((l) => l.id === lineId);
    if (!line) return null;
    const detail = await defaultPackageDetailApi.get(line.packageId);
    if (!detail) return null;
    const res = await fetch(configUrl(planId, lineId), { headers: authHeaders() });
    if (res.status === 401) throw new UnauthorizedError();
    if (res.status === 404) return null;
    if (!res.ok) throw new Error('Could not load the configuration');
    const body = (await res.json()) as { configuration: ConfigData | null };
    return { line, detail, configuration: body.configuration };
  },
  async save(planId, lineId, body) {
    const res = await fetch(configUrl(planId, lineId), {
      method: 'PUT',
      headers: authHeaders({ 'Content-Type': 'application/json' }),
      body: JSON.stringify(body),
    });
    if (res.status === 401) throw new UnauthorizedError();
    if (res.ok) return { status: 'ok' };
    const b = (await res.json().catch(() => ({}))) as { code?: string; message?: string; errors?: Record<string, string> };
    if (res.status === 400) return { status: 'invalid', errors: b.errors ?? {} };
    if (res.status === 422) return { status: 'rejected', code: b.code ?? 'REJECTED', message: b.message ?? 'We could not save that configuration.' };
    throw new Error('Could not save the configuration');
  },
};

/** Editable copy of the configuration; `part` is '' when nothing is chosen. */
export interface Draft {
  part: PartChoice;
  tierId: string;
  rooms: number;
  roomTypeIds: string[];
  /** Optional exterior areas the customer added (included areas are always part of the exterior). */
  optionalAreaIds: string[];
}

const SCOPE_TO_PART: Record<ScopeName, PartChoice> = { INTERIOR: 'int', EXTERIOR: 'ext', BOTH: 'both' };
const PART_TO_SCOPE: Record<Exclude<PartChoice, ''>, ScopeName> = { int: 'INTERIOR', ext: 'EXTERIOR', both: 'BOTH' };

export const interiorOf = (d: PackageDetailData) => d.parts.find((p) => p.kind === 'INTERIOR');
export const exteriorOf = (d: PackageDetailData) => d.parts.find((p) => p.kind === 'EXTERIOR');

/** Fits the per-room type list to `rooms`: keeps choices, then repeats the allowed types in order. */
export function fitRoomTypes(detail: PackageDetailData, current: string[], rooms: number): string[] {
  const allowed = interiorOf(detail)?.scopes ?? [];
  return Array.from({ length: rooms }, (_, i) => current[i] ?? allowed[i % Math.max(allowed.length, 1)]?.refId ?? '');
}

export function draftFrom(ctx: ConfigContext): Draft {
  const { detail, configuration: c } = ctx;
  const optionalIds = new Set((exteriorOf(detail)?.scopes ?? []).filter((s) => s.optional).map((s) => s.refId));
  const middle = detail.tiers[Math.min(1, detail.tiers.length - 1)]?.id ?? '';
  const rooms = c?.rooms ?? detail.defaultRooms;
  return {
    part: c ? SCOPE_TO_PART[c.scope] : 'both', // AC-036: the default room count N is preselected
    tierId: c?.tierId ?? middle,
    rooms,
    roomTypeIds: fitRoomTypes(detail, c?.roomTypeIds ?? [], rooms),
    optionalAreaIds: (c?.areaIds ?? []).filter((a) => optionalIds.has(a)),
  };
}

export function toBody(d: Draft): SaveBody {
  const interior = d.part === 'int' || d.part === 'both';
  const exterior = d.part === 'ext' || d.part === 'both';
  return {
    scope: d.part === '' ? '' : PART_TO_SCOPE[d.part],
    tierId: d.tierId || null,
    rooms: interior ? d.rooms : null,
    roomTypeIds: interior ? d.roomTypeIds : [],
    areaIds: exterior ? d.optionalAreaIds : [],
  };
}

export interface Price {
  interior: number | null;
  extraRooms: number;
  extraRoomPrice: number;
  extraTotal: number;
  exterior: number | null;
  total: number;
}

/** Live price preview in minor units; an unselected part adds nothing (AC-035) and rooms above N add the tier's extra-room price (AC-037). */
export function priceOf(detail: PackageDetailData, d: Draft): Price {
  const ip = interiorOf(detail)?.prices.find((p) => p.tierId === d.tierId);
  const ep = exteriorOf(detail)?.prices.find((p) => p.tierId === d.tierId);
  const hasInt = d.part === 'int' || d.part === 'both';
  const hasExt = d.part === 'ext' || d.part === 'both';
  const extraRooms = hasInt ? Math.max(0, d.rooms - detail.defaultRooms) : 0;
  const extraRoomPrice = ip?.extraRoomPrice ?? 0;
  const extraTotal = extraRooms * extraRoomPrice;
  const optional = (exteriorOf(detail)?.scopes ?? []).filter((s) => s.optional && d.optionalAreaIds.includes(s.refId)).reduce((n, s) => n + (s.optionalPrice ?? 0), 0);
  const interior = hasInt ? (ip?.basePrice ?? 0) : null;
  const exterior = hasExt ? (ep?.basePrice ?? 0) + optional : null;
  return { interior, extraRooms, extraRoomPrice, extraTotal, exterior, total: (interior ?? 0) + extraTotal + (exterior ?? 0) };
}

export interface Notice {
  kind: 'info' | 'error';
  title: string;
  text: string;
}

export interface ConfigureState {
  view: 'loading' | 'ready' | 'error';
  signedOut: boolean;
  ctx: ConfigContext | null;
  draft: Draft | null;
  busy: boolean;
  notice: Notice | null;
  fieldErrors: Record<string, string>;
  /** True when the last save found that no part is chosen (validation state). */
  partMissing: boolean;
  retry: () => void;
  patch: (p: Partial<Draft>) => void;
  stepRooms: (delta: number) => void;
  /** Saves the draft; resolves true when stored. */
  save: () => Promise<boolean>;
}

/** Shared loading, editing and saving of one plan line's configuration (SCR-013 and SCR-014). */
export function useConfigure(api: PlanConfigureApi): ConfigureState {
  const { lineId = '' } = useParams();
  const [signedOut, setSignedOut] = useState(sessionCredential() === null);
  const [planId] = useState(currentPlanId);
  const [view, setView] = useState<'loading' | 'ready' | 'error'>('loading');
  const [attempt, setAttempt] = useState(0);
  const [ctx, setCtx] = useState<ConfigContext | null>(null);
  const [draft, setDraft] = useState<Draft | null>(null);
  const [busy, setBusy] = useState(false);
  const [notice, setNotice] = useState<Notice | null>(null);
  const [fieldErrors, setFieldErrors] = useState<Record<string, string>>({});
  const [partMissing, setPartMissing] = useState(false);

  useEffect(() => {
    if (signedOut) return;
    let cancelled = false;
    api.load(planId, lineId).then(
      (c) => {
        if (cancelled) return;
        if (!c) return setView('error');
        setCtx(c);
        setDraft(draftFrom(c));
        setView('ready');
      },
      (e: unknown) => {
        if (cancelled) return;
        if (e instanceof UnauthorizedError) setSignedOut(true);
        else setView('error');
      },
    );
    return () => {
      cancelled = true;
    };
  }, [api, planId, lineId, signedOut, attempt]);

  const retry = useCallback(() => {
    setView('loading');
    setAttempt((n) => n + 1);
  }, []);

  const patch = useCallback((p: Partial<Draft>) => {
    setNotice(null);
    setFieldErrors({});
    if (p.part) setPartMissing(false);
    setDraft((d) => (d ? { ...d, ...p } : d));
  }, []);

  const stepRooms = useCallback(
    (delta: number) => {
      if (!ctx || !draft) return;
      const { defaultRooms, maxRooms } = ctx.detail;
      const next = draft.rooms + delta;
      if (next < defaultRooms) {
        // AC-038: keep N and explain that the N rooms are included in the price.
        setNotice({ kind: 'info', title: 'Rooms stay at the included count.', text: `${defaultRooms} rooms are included in the price, so the price does not decrease for fewer rooms.` });
        return;
      }
      if (next > maxRooms) {
        setNotice({ kind: 'error', title: `Maximum is ${maxRooms} rooms for this package.`, text: 'Reduce the count or ask for a custom quote.' });
        return;
      }
      setNotice(null);
      setDraft({ ...draft, rooms: next, roomTypeIds: fitRoomTypes(ctx.detail, draft.roomTypeIds, next) });
    },
    [ctx, draft],
  );

  const save = useCallback(async () => {
    if (!draft) return false;
    if (draft.part === '') {
      setPartMissing(true);
      return false;
    }
    setBusy(true);
    setNotice(null);
    setFieldErrors({});
    try {
      const r = await api.save(planId, lineId, toBody(draft));
      if (r.status === 'ok') return true;
      if (r.status === 'invalid') setFieldErrors(r.errors);
      else if (r.code === 'PART_REQUIRED') setPartMissing(true);
      else setNotice({ kind: 'error', title: 'We could not save this configuration.', text: r.message });
      return false;
    } catch (e) {
      if (e instanceof UnauthorizedError) setSignedOut(true);
      else setNotice({ kind: 'error', title: 'Something went wrong.', text: 'Please try again.' });
      return false;
    } finally {
      setBusy(false);
    }
  }, [api, draft, planId, lineId]);

  return { view, signedOut, ctx, draft, busy, notice, fieldErrors, partMissing, retry, patch, stepRooms, save };
}

export function LoadFailed({ label, retry }: { label: string; retry: () => void }) {
  return (
    <section aria-label={label}>
      <div className="alert error" role="alert">
        <div>
          <strong>Something went wrong.</strong> We could not load this plan line.{' '}
          <button type="button" className="btn small secondary" onClick={retry}>Try again</button>{' '}
          <Link className="btn small" to="/plan-builder">Back to plan builder</Link>
        </div>
      </div>
    </section>
  );
}

/** Rooms to decorate: N included, up to the maximum (AC-036..AC-038). */
export function RoomCount({ id, detail, draft, price, onStep }: {
  id: string;
  detail: PackageDetailData;
  draft: Draft;
  price: Price;
  onStep: (delta: number) => void;
}) {
  return (
    <fieldset className="card">
      <legend>Interior rooms</legend>
      <p>
        Includes <strong>{detail.defaultRooms} rooms</strong>. Each additional room adds the extra-room price for the chosen tier ({formatMoney(price.extraRoomPrice)}).
      </p>
      <div className="row between">
        <span id={`l-${id}`}>Rooms to decorate</span>
        <span className="row">
          <button type="button" className="btn small secondary" aria-label="Fewer rooms" onClick={() => onStep(-1)}>-</button>
          <output id={id} aria-live="polite" aria-labelledby={`l-${id}`}>{draft.rooms}</output>
          <button type="button" className="btn small secondary" aria-label="More rooms" onClick={() => onStep(1)}>+</button>
        </span>
      </div>
      <p className="small muted">
        Minimum {detail.defaultRooms} (included), maximum {detail.maxRooms} rooms. Extra rooms: <strong>{price.extraRooms}</strong>.
      </p>
    </fieldset>
  );
}

export function TierChoice({ detail, draft, onChange }: { detail: PackageDetailData; draft: Draft; onChange: (tierId: string) => void }) {
  return (
    <fieldset className="card">
      <legend>Service tier</legend>
      <div className="row">
        {detail.tiers.map((t) => (
          <label key={t.id}>
            <input type="radio" name="tier" value={t.id} checked={draft.tierId === t.id} onChange={() => onChange(t.id)} /> {t.name}
          </label>
        ))}
      </div>
      <p className="small muted">The tier changes item quantity and quality, and the part prices below.</p>
    </fieldset>
  );
}

/** Live price: interior (N rooms included), extra rooms, exterior, and the total before discounts. */
export function PriceSummary({ detail, price }: { detail: PackageDetailData; price: Price }) {
  return (
    <aside className="card" aria-label="Live price">
      <h2>Your package</h2>
      <dl className="kv">
        <dt>Package</dt>
        <dd>{detail.name}</dd>
        {price.interior !== null && (
          <>
            <dt>Interior part ({detail.defaultRooms} rooms included)</dt>
            <dd>{formatMoney(price.interior)}</dd>
            <dt>Extra rooms ({price.extraRooms})</dt>
            <dd>{formatMoney(price.extraTotal)}</dd>
          </>
        )}
        {price.exterior !== null && (
          <>
            <dt>Exterior part</dt>
            <dd>{formatMoney(price.exterior)}</dd>
          </>
        )}
        <dt>Add-ons</dt>
        <dd>{formatMoney(0)}</dd>
      </dl>
      <p className="row between">
        <strong>Total before discounts</strong>
        <strong className="price">{formatMoney(price.total)}</strong>
      </p>
      <p className="visually-hidden" role="status" aria-live="polite">{`Total before discounts ${formatMoney(price.total)}`}</p>
      <p className="small muted">Discounts, tax and loyalty are applied on the price summary.</p>
    </aside>
  );
}

/** SCR-013 Configure package: interior, exterior or both (states: default, validation, loading). AC-035, AC-039. */
export function PlanConfigure({ api = defaultPlanConfigureApi }: { api?: PlanConfigureApi }) {
  const s = useConfigure(api);
  const navigate = useNavigate();

  if (s.signedOut) return <Navigate to="/signin" replace />;
  if (s.view === 'loading') return <LoadingState label="Configure package: loading state" text="Loading your package..." />;
  if (s.view === 'error' || !s.ctx || !s.draft) return <LoadFailed label="Configure package: error state" retry={s.retry} />;

  const { detail, line } = s.ctx;
  const draft = s.draft;
  const price = priceOf(detail, draft);
  const hasInt = draft.part === 'int' || draft.part === 'both';
  const hasExt = draft.part === 'ext' || draft.part === 'both';
  const areas = exteriorOf(detail)?.scopes ?? [];

  const heading = <h1>Configure: {line.packageName}{s.partMissing ? '' : `, ${line.season} ${line.year}`}</h1>;

  if (s.partMissing) {
    return (
      <section aria-label="Configure package: validation state">
        {heading}
        <div className="alert error" role="alert" id="part-error">
          <div><strong>Choose at least one part.</strong> Select interior, exterior or both to continue.</div>
        </div>
        <PartToggle value={draft.part} invalid describedBy="part-error" onChange={(part) => s.patch({ part })} />
      </section>
    );
  }

  async function saveAndContinue() {
    if (!(await s.save())) return;
    navigate(hasInt ? `/plan-builder/${line.id}/rooms` : '/plan-builder');
  }

  return (
    <section aria-label="Configure package: default state">
      {heading}
      <ol className="steps" aria-label="Configure steps">
        <li aria-current="step">Parts</li>
        <li>Rooms and areas</li>
        <li>Tier</li>
        <li>Add-ons</li>
      </ol>
      {s.notice && (
        <div className={s.notice.kind === 'error' ? 'alert error' : 'alert info'} role={s.notice.kind === 'error' ? 'alert' : 'status'}>
          <div><strong>{s.notice.title}</strong> {s.notice.text}</div>
        </div>
      )}
      <div className="layout-2">
        <div className="stack">
          <PartToggle value={draft.part} onChange={(part) => s.patch({ part })} />

          {hasExt && (
            <fieldset className="card">
              <legend>Exterior areas</legend>
              {areas.map((a) => {
                const items = [...new Set(a.items.map((i) => i.name))];
                const label = `${a.name}${items.length > 0 ? ` (${items.join(', ')})` : a.optional ? ' (optional area)' : ''}`;
                return (
                  <div className="row between" key={a.refId}>
                    <label>
                      <input
                        type="checkbox"
                        checked={!a.optional || draft.optionalAreaIds.includes(a.refId)}
                        disabled={!a.optional}
                        onChange={(e) =>
                          s.patch({ optionalAreaIds: e.target.checked ? [...draft.optionalAreaIds, a.refId] : draft.optionalAreaIds.filter((x) => x !== a.refId) })
                        }
                      />{' '}
                      {label}
                    </label>
                    {a.optional ? <span className="price">+ {formatMoney(a.optionalPrice ?? 0)}</span> : <span className="muted small">included</span>}
                  </div>
                );
              })}
              {s.fieldErrors.areaIds && <p className="error-text" role="alert">{s.fieldErrors.areaIds}</p>}
            </fieldset>
          )}

          {hasInt && <RoomCount id="f-rooms" detail={detail} draft={draft} price={price} onStep={s.stepRooms} />}

          <TierChoice detail={detail} draft={draft} onChange={(tierId) => s.patch({ tierId })} />

          <p>
            {hasInt && <><Link to={`/plan-builder/${line.id}/rooms`}>Choose room types</Link> &middot; </>}
            <Link to={`/packages/${detail.id}`}>Compare tiers</Link>
          </p>
        </div>
        <div className="stack">
          <PriceSummary detail={detail} price={price} />
          <button type="button" className="btn" disabled={s.busy} onClick={() => void saveAndContinue()}>
            {hasInt ? 'Save and choose room types' : 'Save configuration'}
          </button>
        </div>
      </div>
    </section>
  );
}
