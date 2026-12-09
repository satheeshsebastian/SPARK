import { useEffect, useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import { PackageImage, formatMoney } from './Packages';
import { LoadingState } from './Profile';

export interface DetailTier { id: string; code: string; name: string; description: string | null; qualityRules: string | null }
export interface DetailItem {
  catalogItemId: string;
  name: string;
  unit: string;
  perTier: { tierId: string; quantity: number; qualityNote: string | null }[];
}
export interface DetailScope { refId: string; name: string; optional: boolean; optionalPrice: number | null; items: DetailItem[] }
export interface DetailPart {
  kind: 'INTERIOR' | 'EXTERIOR';
  scopes: DetailScope[];
  prices: { tierId: string; basePrice: number; extraRoomPrice: number | null }[];
}
export interface PackageDetailData {
  id: string;
  name: string;
  collection: string;
  description: string | null;
  imageUrl: string | null;
  altText: string | null;
  defaultRooms: number;
  maxRooms: number;
  configVersion: number;
  tiers: DetailTier[];
  parts: DetailPart[];
  addOns: { id: string; name: string; price: number; maxQuantity: number }[];
  restrictions: string[];
}

/** `null` means the package is not available (404 PACKAGE_NOT_AVAILABLE: draft, retired or outside its booking window). */
export interface PackageDetailApi {
  get: (id: string) => Promise<PackageDetailData | null>;
}

export const defaultPackageDetailApi: PackageDetailApi = {
  async get(id) {
    const res = await fetch(`/api/v1/catalog/packages/${encodeURIComponent(id)}`);
    if (res.status === 404) return null;
    if (!res.ok) throw new Error('Could not load the package');
    return (await res.json()) as PackageDetailData;
  },
};

type View = { status: 'loading' } | { status: 'error' } | { status: 'retired' } | { status: 'ready'; data: PackageDetailData };
type Scope = 'int' | 'ext' | 'both';

/** SCR-011 Package detail (states: default, retired, loading, error). AC-030, AC-031: contents, quality notes and prices switch per tier without a reload. */
export function PackageDetail({ api = defaultPackageDetailApi }: { api?: PackageDetailApi }) {
  const { id = '' } = useParams();
  // Keyed by id so navigating to another package starts again in the loading state.
  return <PackageDetailView key={id} id={id} api={api} />;
}

function PackageDetailView({ id, api }: { id: string; api: PackageDetailApi }) {
  const [view, setView] = useState<View>({ status: 'loading' });
  const [tierId, setTierId] = useState('');
  const [scope, setScope] = useState<Scope>('both');
  const [rooms, setRooms] = useState(0);

  useEffect(() => {
    let cancelled = false;
    api.get(id).then(
      (data) => {
        if (cancelled) return;
        if (data === null) return setView({ status: 'retired' });
        const middle = data.tiers[Math.min(1, data.tiers.length - 1)];
        setTierId(middle?.id ?? '');
        setRooms(data.defaultRooms);
        setView({ status: 'ready', data });
      },
      () => !cancelled && setView({ status: 'error' }),
    );
    return () => {
      cancelled = true;
    };
  }, [api, id]);

  if (view.status === 'loading') return <LoadingState label="Package detail: loading state" text="Loading package contents..." />;

  if (view.status === 'retired') {
    return (
      <section aria-label="Package detail: retired state">
        <h1>Package not available</h1>
        <div className="alert warn" role="status">
          <div><strong>No longer available.</strong> This package was retired or is not open for booking. Orders that already include it are not affected.</div>
        </div>
        <Link className="btn" to="/packages">See current packages</Link>
      </section>
    );
  }

  if (view.status === 'error') {
    return (
      <section aria-label="Package detail: error state">
        <div className="alert error" role="alert">
          <div>
            <strong>Something went wrong.</strong> We could not load this package. <Link className="btn small" to="/packages">Back to packages</Link>
          </div>
        </div>
      </section>
    );
  }

  const d = view.data;
  const tier = d.tiers.find((t) => t.id === tierId) ?? d.tiers[0];
  const interior = d.parts.find((p) => p.kind === 'INTERIOR');
  const exterior = d.parts.find((p) => p.kind === 'EXTERIOR');
  const priceOf = (p: DetailPart | undefined) => p?.prices.find((x) => x.tierId === tier?.id);
  const intPrice = priceOf(interior);
  const extPrice = priceOf(exterior);
  const showInt = scope !== 'ext';
  const showExt = scope !== 'int';
  const extra = Math.max(0, rooms - d.defaultRooms);
  const xrp = intPrice?.extraRoomPrice ?? 0;
  const intTotal = showInt ? (intPrice?.basePrice ?? 0) : 0;
  const xrTotal = showInt ? extra * xrp : 0;
  const extTotal = showExt ? (extPrice?.basePrice ?? 0) : 0;
  const total = intTotal + xrTotal + extTotal;

  const rows = d.parts
    .filter((p) => (p.kind === 'INTERIOR' ? showInt : showExt))
    .flatMap((p) =>
      p.scopes.flatMap((s) =>
        s.items.map((i) => ({
          key: `${p.kind}-${s.refId}-${i.catalogItemId}`,
          area: `${p.kind === 'INTERIOR' ? 'Interior' : 'Exterior'}: ${s.name}${s.optional ? ' (optional area)' : ''}`,
          item: i.name,
          content: i.perTier.find((t) => t.tierId === tier?.id),
        })),
      ),
    );

  return (
    <section aria-label="Package detail: default state">
      <h1>{d.name}</h1>
      <p className="muted">{d.collection} collection. A package has an interior part and an exterior part; take either or both.</p>
      {d.description && <p>{d.description}</p>}
      <div className="layout-2">
        <div className="stack">
          <PackageImage entry={d} />
          <fieldset className="card">
            <legend>Service tier</legend>
            <div className="row">
              {d.tiers.map((t) => (
                <label key={t.id}>
                  <input type="radio" name="tier" value={t.id} checked={t.id === tier?.id} onChange={() => setTierId(t.id)} /> {t.name}
                </label>
              ))}
            </div>
            <p className="small muted">The tier changes item quantity and quality, and the part prices below.</p>
            {tier?.description && <p className="small">{tier.description}</p>}
            {tier?.qualityRules && <p className="small">{tier.qualityRules}</p>}
          </fieldset>
          <fieldset className="card">
            <legend>What should we decorate?</legend>
            <div className="row">
              <label><input type="radio" name="scope" value="int" checked={scope === 'int'} onChange={() => setScope('int')} /> Interior only</label>
              <label><input type="radio" name="scope" value="ext" checked={scope === 'ext'} onChange={() => setScope('ext')} /> Exterior only</label>
              <label><input type="radio" name="scope" value="both" checked={scope === 'both'} onChange={() => setScope('both')} /> Interior and exterior</label>
            </div>
            <p className="small muted">Each part is priced separately. Pick one per home and season, or both.</p>
          </fieldset>
          <section className="card" aria-label="Package contents">
            <h2>What is included</h2>
            <p className="small muted">
              Quantities change with the tier you select. Interior covers {d.defaultRooms} rooms by default; extra rooms are priced separately.
            </p>
            <div className="table-wrap" role="region" aria-label={`Included items and quantities for the ${tier?.name ?? ''} tier`} tabIndex={0}>
              <table>
                <caption className="visually-hidden">Included items and quantities for the {tier?.name} tier</caption>
                <thead>
                  <tr>
                    <th scope="col">Part and area</th>
                    <th scope="col">Catalog item</th>
                    <th scope="col">{tier?.name} qty</th>
                    <th scope="col">Quality note</th>
                  </tr>
                </thead>
                <tbody>
                  {rows.map((r) => (
                    <tr key={r.key}>
                      <th scope="row">{r.area}</th>
                      <td>{r.item}</td>
                      <td>{r.content?.quantity ?? '-'}</td>
                      <td>{r.content?.qualityNote ?? ''}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </section>
          {showInt && (
            <fieldset className="card">
              <legend>Interior rooms</legend>
              <p>
                Includes <strong>{d.defaultRooms} rooms</strong>. Each additional room adds the extra-room price for the chosen tier ({formatMoney(xrp)}).
              </p>
              <div className="row between">
                <span id="l-rooms">Rooms to decorate</span>
                <span className="row">
                  <button type="button" className="btn small secondary" aria-label="Fewer rooms" disabled={rooms <= d.defaultRooms} onClick={() => setRooms((n) => Math.max(d.defaultRooms, n - 1))}>-</button>
                  <output aria-live="polite" aria-labelledby="l-rooms">{rooms}</output>
                  <button type="button" className="btn small secondary" aria-label="More rooms" disabled={rooms >= d.maxRooms} onClick={() => setRooms((n) => Math.min(d.maxRooms, n + 1))}>+</button>
                </span>
              </div>
              <p className="small muted">Minimum {d.defaultRooms} (included), maximum {d.maxRooms} rooms. Extra rooms: <strong>{extra}</strong>.</p>
            </fieldset>
          )}
          {d.addOns.length > 0 && (
            <section className="card" aria-label="Add-ons">
              <h2>Add-ons</h2>
              <ul>
                {d.addOns.map((a) => (
                  <li key={a.id}>{a.name}: {formatMoney(a.price)} each (up to {a.maxQuantity})</li>
                ))}
              </ul>
            </section>
          )}
          {d.restrictions.length > 0 && (
            <section className="card" aria-label="Restrictions">
              <h2>Restrictions</h2>
              <ul>
                {d.restrictions.map((r) => <li key={r}>{r}</li>)}
              </ul>
            </section>
          )}
        </div>
        <div className="stack">
          <aside className="card" aria-label="Live price">
            <h2>Your package</h2>
            <dl className="kv">
              <dt>Package</dt>
              <dd>{d.name}</dd>
              {showInt && (
                <>
                  <dt>Interior part ({rooms} rooms)</dt>
                  <dd>{formatMoney(intTotal)}</dd>
                  <dt>Extra rooms</dt>
                  <dd>{formatMoney(xrTotal)}</dd>
                </>
              )}
              {showExt && (
                <>
                  <dt>Exterior part</dt>
                  <dd>{formatMoney(extTotal)}</dd>
                </>
              )}
            </dl>
            <p className="row between">
              <strong>Total before discounts</strong>
              <strong className="price">{formatMoney(total)}</strong>
            </p>
            <p role="status" aria-live="polite" className="visually-hidden">{`${tier?.name} tier: total ${formatMoney(total)}`}</p>
            <p className="small muted">Discounts, tax and loyalty are applied on the price summary.</p>
          </aside>
          <div className="card">
            <Link className="btn" to={`/plan-builder?packageId=${d.id}`}>Configure and add to plan</Link>{' '}
            <Link className="btn secondary" to={`/gift?packageId=${d.id}`}>Gift this package</Link>
            <p className="small">Not sure? <Link to="/availability">Check my address</Link> first.</p>
          </div>
        </div>
      </div>
    </section>
  );
}
