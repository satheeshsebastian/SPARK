import { useEffect, useId, useRef, useState, type FormEvent } from 'react';
import { Link, useParams } from 'react-router-dom';
import {
  defaultApi,
  windowLabel,
  type ApiResult,
  type NamedDto,
  type PackageDetail,
  type PackagesApi,
  type PriceInput,
  type ScopeInput,
  type SeasonDto,
  type TierDto,
} from './PackagesAdmin';

const COLLECTIONS = ['Fall', 'Spring', 'Christmas', 'Summer'];
type Kind = 'INTERIOR' | 'EXTERIOR';

interface Cell {
  qty: string;
  note: string;
}
interface Row {
  key: string;
  scopeId: string;
  itemId: string;
  cells: Record<string, Cell>;
}
interface AreaOption {
  optional: boolean;
  price: string;
}
interface Lookups {
  tiers: TierDto[];
  items: NamedDto[];
  rooms: NamedDto[];
  areas: NamedDto[];
  seasons: SeasonDto[];
  addOns: { catalogItemId: string; packageIds: string[]; active: boolean }[];
}

type Load = { kind: 'loading' } | { kind: 'ready' } | { kind: 'notfound' } | { kind: 'forbidden' } | { kind: 'unauthenticated' } | { kind: 'error' };

export const toCents = (s: string): number => Math.round(Number.parseFloat(s) * 100);
export const toMoney = (cents: number | null | undefined): string => (cents === null || cents === undefined ? '' : (cents / 100).toFixed(2));

function latest(detail: PackageDetail, part: Kind, tierId: string) {
  return detail.prices.filter((p) => p.part === part && p.tierId === tierId).sort((a, b) => b.version - a.version)[0];
}

/** SCR-054 Edit package: parts, items, prices (states: default, error; also "New package" when there is no :id). */
export function PackageEdit({ api = defaultApi }: { api?: PackagesApi }) {
  const { id } = useParams();
  const uid = useId();
  const pkgId = useRef<string | undefined>(id);
  const rowSeq = useRef(0);
  const [load, setLoad] = useState<Load>({ kind: 'loading' });
  const [lookups, setLookups] = useState<Lookups>({ tiers: [], items: [], rooms: [], areas: [], seasons: [], addOns: [] });
  const [detail, setDetail] = useState<PackageDetail | null>(null);
  const [name, setName] = useState('');
  const [collection, setCollection] = useState(COLLECTIONS[0]);
  const [defaultRooms, setDefaultRooms] = useState('3');
  const [maxRooms, setMaxRooms] = useState('8');
  const [seasonWindowId, setSeasonWindowId] = useState('');
  const [description, setDescription] = useState('');
  const [imageUrl, setImageUrl] = useState('');
  const [imageAlt, setImageAlt] = useState('');
  const [status, setStatus] = useState('DRAFT');
  const [prices, setPrices] = useState<Record<string, string>>({});
  const [initialPrices, setInitialPrices] = useState<Record<string, string>>({});
  const [rows, setRows] = useState<Record<Kind, Row[]>>({ INTERIOR: [], EXTERIOR: [] });
  const [areaOptions, setAreaOptions] = useState<Record<string, AreaOption>>({});
  const [initialParts, setInitialParts] = useState<Record<Kind, string>>({ INTERIOR: '[]', EXTERIOR: '[]' });
  const [pick, setPick] = useState<Record<Kind, { scope: string; item: string }>>({
    INTERIOR: { scope: '', item: '' },
    EXTERIOR: { scope: '', item: '' },
  });
  const [saving, setSaving] = useState(false);
  const [savedVersion, setSavedVersion] = useState<number | null>(null);
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [missing, setMissing] = useState<string[] | null>(null);
  const [failure, setFailure] = useState<string | null>(null);

  const nameOf = (list: NamedDto[], key: string) => list.find((x) => x.id === key)?.name ?? 'Unknown';

  const fill = (d: PackageDetail, tiers: TierDto[]) => {
    setDetail(d);
    setName(d.name);
    setCollection(d.collection);
    setDefaultRooms(String(d.defaultRooms));
    setMaxRooms(String(d.maxRooms));
    setSeasonWindowId(d.seasonWindowId ?? '');
    setDescription(d.description ?? '');
    setImageUrl(d.imageUrl ?? '');
    setImageAlt(d.imageAlt ?? '');
    setStatus(d.status);
    const p: Record<string, string> = {};
    for (const t of tiers) {
      p[`INTERIOR:${t.id}`] = toMoney(latest(d, 'INTERIOR', t.id)?.basePrice);
      p[`EXTRA:${t.id}`] = toMoney(latest(d, 'INTERIOR', t.id)?.extraRoomPrice);
      p[`EXTERIOR:${t.id}`] = toMoney(latest(d, 'EXTERIOR', t.id)?.basePrice);
    }
    setPrices(p);
    setInitialPrices(p);
    const nextRows: Record<Kind, Row[]> = { INTERIOR: [], EXTERIOR: [] };
    const opts: Record<string, AreaOption> = {};
    for (const part of d.parts) {
      for (const s of part.scopes) {
        const scopeId = (part.kind === 'INTERIOR' ? s.roomTypeId : s.areaId) ?? '';
        if (part.kind === 'EXTERIOR') opts[scopeId] = { optional: s.optional, price: toMoney(s.optionalPrice) };
        for (const item of s.items) {
          nextRows[part.kind].push({
            key: `r${rowSeq.current++}`,
            scopeId,
            itemId: item.catalogItemId,
            cells: Object.fromEntries(item.perTier.map((t) => [t.tierId, { qty: String(t.quantity), note: t.qualityNote ?? '' }])),
          });
        }
      }
    }
    setRows(nextRows);
    setAreaOptions(opts);
    setInitialParts({ INTERIOR: JSON.stringify(partPayload('INTERIOR', nextRows.INTERIOR, opts)), EXTERIOR: JSON.stringify(partPayload('EXTERIOR', nextRows.EXTERIOR, opts)) });
  };

  useEffect(() => {
    let cancelled = false;
    Promise.all([api.tiers(), api.items(), api.roomTypes(), api.areas(), api.seasons(), api.addOns(), id ? api.get(id) : Promise.resolve(null)])
      .then(([tiers, items, rooms, areas, seasons, addOns, pkg]) => {
        if (cancelled) return;
        const all: (ApiResult<unknown> | null)[] = [tiers, items, rooms, areas, seasons, pkg];
        const bad = all.find((r) => r !== null && r.kind !== 'ok');
        if (bad) {
          setLoad({ kind: bad.kind === 'forbidden' || bad.kind === 'unauthenticated' || bad.kind === 'notfound' ? bad.kind : 'error' });
          return;
        }
        if (tiers.kind !== 'ok' || items.kind !== 'ok' || rooms.kind !== 'ok' || areas.kind !== 'ok' || seasons.kind !== 'ok') return;
        const tierList = [...tiers.value];
        setLookups({
          tiers: tierList,
          items: items.value,
          rooms: rooms.value,
          areas: areas.value,
          seasons: seasons.value,
          addOns: addOns.kind === 'ok' ? addOns.value : [],
        });
        if (pkg && pkg.kind === 'ok') fill(pkg.value, tierList);
        setLoad({ kind: 'ready' });
      })
      .catch(() => !cancelled && setLoad({ kind: 'error' }));
    return () => {
      cancelled = true;
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [api, id]);

  function partPayload(kind: Kind, list: Row[], opts: Record<string, AreaOption>): ScopeInput[] {
    const scopes: ScopeInput[] = [];
    for (const r of list) {
      const perTier = Object.entries(r.cells)
        .filter(([, c]) => c.qty.trim() !== '')
        .map(([tierId, c]) => ({ tierId, quantity: Number.parseInt(c.qty, 10), qualityNote: c.note.trim() }));
      if (perTier.length === 0) continue;
      let scope = scopes.find((s) => (kind === 'INTERIOR' ? s.roomTypeId : s.areaId) === r.scopeId);
      if (!scope) {
        const o = kind === 'EXTERIOR' ? opts[r.scopeId] : undefined;
        scope = {
          ...(kind === 'INTERIOR' ? { roomTypeId: r.scopeId } : { areaId: r.scopeId }),
          optional: o?.optional ?? false,
          optionalPrice: o?.optional ? toCents(o.price) : null,
          items: [],
        };
        scopes.push(scope);
      }
      scope.items.push({ catalogItemId: r.itemId, perTier });
    }
    return scopes;
  }

  const showFailure = (r: ApiResult<unknown>, step: string): boolean => {
    if (r.kind === 'ok') return false;
    if (r.kind === 'invalid') setErrors(r.errors);
    else if (r.kind === 'incomplete') setMissing(r.missing);
    else if (r.kind === 'conflict') setFailure(`${step}: the package status does not allow this.`);
    else if (r.kind === 'notfound') setLoad({ kind: 'notfound' });
    else setLoad({ kind: r.kind });
    return true;
  };

  const onSubmit = async (e: FormEvent) => {
    e.preventDefault();
    setSavedVersion(null);
    setErrors({});
    setMissing(null);
    setFailure(null);

    const clientErrors: Record<string, string> = {};
    if (!name.trim()) clientErrors.name = 'Name is required.';
    for (const [k, v] of Object.entries(prices)) {
      if (v.trim() !== '' && !(toCents(v) > 0 || (k.startsWith('EXTRA:') && toCents(v) >= 0))) clientErrors[`price:${k}`] = 'Enter a price greater than zero.';
    }
    const optionalProblem = Object.entries(areaOptions).find(([, o]) => o.optional && !(toCents(o.price) > 0));
    if (optionalProblem) clientErrors[`optional:${optionalProblem[0]}`] = 'An optional area needs a price greater than zero.';
    if (Object.keys(clientErrors).length > 0) {
      setErrors(clientErrors);
      return;
    }

    setSaving(true);
    try {
      const input = {
        name: name.trim(),
        collection,
        defaultRooms: defaultRooms.trim() === '' ? null : Number.parseInt(defaultRooms, 10),
        maxRooms: maxRooms.trim() === '' ? null : Number.parseInt(maxRooms, 10),
        seasonWindowId: seasonWindowId || null,
        description: description.trim(),
        imageUrl: imageUrl.trim(),
        imageAlt: imageAlt.trim(),
      };
      let result = pkgId.current ? await api.update(pkgId.current, input) : await api.create(input);
      if (showFailure(result, 'Save')) return;
      if (result.kind !== 'ok') return;
      pkgId.current = result.value.id;
      let current = result.value;

      for (const kind of ['INTERIOR', 'EXTERIOR'] as Kind[]) {
        const payload = partPayload(kind, rows[kind], areaOptions);
        const text = JSON.stringify(payload);
        if (text === initialParts[kind]) continue;
        result = await api.savePart(current.id, kind, payload);
        if (showFailure(result, 'Save items')) return;
        if (result.kind === 'ok') {
          current = result.value;
          setInitialParts((p) => ({ ...p, [kind]: text }));
        }
      }

      const changes: PriceInput[] = [];
      for (const t of lookups.tiers) {
        const iKey = `INTERIOR:${t.id}`;
        const xKey = `EXTRA:${t.id}`;
        const eKey = `EXTERIOR:${t.id}`;
        if ((prices[iKey] !== initialPrices[iKey] || prices[xKey] !== initialPrices[xKey]) && (prices[iKey] ?? '').trim() !== '') {
          changes.push({
            part: 'INTERIOR',
            tierId: t.id,
            basePrice: toCents(prices[iKey]),
            ...((prices[xKey] ?? '').trim() !== '' ? { extraRoomPrice: toCents(prices[xKey]) } : {}),
          });
        }
        if (prices[eKey] !== initialPrices[eKey] && (prices[eKey] ?? '').trim() !== '') {
          changes.push({ part: 'EXTERIOR', tierId: t.id, basePrice: toCents(prices[eKey]) });
        }
      }
      if (changes.length > 0) {
        result = await api.savePrices(current.id, changes);
        if (showFailure(result, 'Save prices')) return;
        if (result.kind === 'ok') {
          current = result.value;
          setInitialPrices({ ...prices });
        }
      }

      if (status === 'PUBLISHED' && current.status === 'DRAFT') {
        result = await api.publish(current.id);
        if (showFailure(result, 'Publish')) return;
        if (result.kind === 'ok') current = result.value;
      } else if (status === 'RETIRED' && current.status === 'PUBLISHED') {
        result = await api.retire(current.id);
        if (showFailure(result, 'Retire')) return;
        if (result.kind === 'ok') current = result.value;
      }

      setDetail(current);
      setStatus(current.status);
      setSavedVersion(current.version);
    } catch {
      setFailure('We could not save the package. Please try again.');
    } finally {
      setSaving(false);
    }
  };

  const addRow = (kind: Kind) => {
    const { scope, item } = pick[kind];
    if (!scope || !item) {
      setErrors((e) => ({ ...e, [`add:${kind}`]: kind === 'INTERIOR' ? 'Choose a room type and an item.' : 'Choose an area and an item.' }));
      return;
    }
    if (rows[kind].some((r) => r.scopeId === scope && r.itemId === item)) {
      setErrors((e) => ({ ...e, [`add:${kind}`]: 'This item is already in the list for that room type or area.' }));
      return;
    }
    setErrors((e) => Object.fromEntries(Object.entries(e).filter(([k]) => k !== `add:${kind}`)));
    setRows((r) => ({
      ...r,
      [kind]: [...r[kind], { key: `r${rowSeq.current++}`, scopeId: scope, itemId: item, cells: Object.fromEntries(lookups.tiers.map((t) => [t.id, { qty: '1', note: '' }])) }],
    }));
    if (kind === 'EXTERIOR') setAreaOptions((o) => (o[scope] ? o : { ...o, [scope]: { optional: false, price: '' } }));
  };

  const setCell = (kind: Kind, key: string, tierId: string, patch: Partial<Cell>) =>
    setRows((r) => ({
      ...r,
      [kind]: r[kind].map((row) => (row.key === key ? { ...row, cells: { ...row.cells, [tierId]: { ...(row.cells[tierId] ?? { qty: '', note: '' }), ...patch } } } : row)),
    }));

  if (load.kind === 'loading') {
    return (
      <section data-state="loading" aria-label="Edit package: loading state">
        <div role="status" aria-live="polite" aria-busy="true"><p className="muted">Loading package...</p></div>
      </section>
    );
  }
  if (load.kind !== 'ready') {
    const msg =
      load.kind === 'notfound' ? 'This package no longer exists.'
        : load.kind === 'forbidden' ? 'Only a Central Admin can manage packages.'
          : load.kind === 'unauthenticated' ? 'Sign in to manage packages.'
            : 'Could not load the package.';
    return (
      <section data-state="error" aria-label="Edit package: error state">
        <h1>Edit package</h1>
        <div className="alert error" role="alert">
          <div>
            <strong>Something went wrong.</strong> {msg} {load.kind === 'unauthenticated' && <Link to="/staff/signin">Staff sign-in</Link>}{' '}
            <Link to="/admin/packages">Back to packages</Link>
          </div>
        </div>
      </section>
    );
  }

  const basicsKeys = ['name', 'collection', 'defaultRooms', 'maxRooms', 'seasonWindowId', 'description', 'imageUrl', 'imageAlt'];
  const otherErrors = Object.entries(errors).filter(([k]) => !basicsKeys.includes(k) && !k.startsWith('add:') && !k.startsWith('price:') && !k.startsWith('optional:'));
  const hasErrors = Object.keys(errors).length > 0 || missing !== null || failure !== null;
  const fieldError = (key: string, el: string) => (errors[key] ? { 'aria-invalid': true as const, 'aria-describedby': `${uid}-${el}-e` } : {});
  const errText = (key: string, el: string) => errors[key] && <span className="error-text" id={`${uid}-${el}-e`}>{errors[key]}</span>;
  const windowForCollection = lookups.seasons.filter((s) => s.collection === collection);
  const allowedAddOns = detail ? lookups.addOns.filter((a) => a.active && a.packageIds.includes(detail.id)) : [];
  const title = detail ? `Edit package: ${detail.name}` : 'New package';
  const lastPick = (kind: Kind) => pick[kind];

  const itemsTable = (kind: Kind) => {
    const list = rows[kind];
    const scopeLabel = kind === 'INTERIOR' ? 'Room type' : 'Area';
    const scopes = kind === 'INTERIOR' ? lookups.rooms : lookups.areas;
    return (
      <section className="card">
        <h2>{kind === 'INTERIOR' ? 'Interior items (per room type)' : 'Exterior items (per area)'}</h2>
        <div className="table-wrap" role="region" aria-label={kind === 'INTERIOR' ? 'Interior items' : 'Exterior items'} tabIndex={0}>
          <table>
            <caption className="visually-hidden">{kind === 'INTERIOR' ? 'Interior items' : 'Exterior items'}</caption>
            <thead>
              <tr>
                <th scope="col">{scopeLabel}</th>
                <th scope="col">Item</th>
                {lookups.tiers.map((t) => <th scope="col" key={t.id}>{t.name}</th>)}
                <th scope="col"><span className="visually-hidden">Actions</span></th>
              </tr>
            </thead>
            <tbody>
              {list.length === 0 && (
                <tr><td colSpan={lookups.tiers.length + 3} className="muted">No items yet.</td></tr>
              )}
              {list.map((r) => {
                const label = `${nameOf(scopes, r.scopeId)} ${nameOf(lookups.items, r.itemId)}`;
                return (
                  <tr key={r.key}>
                    <th scope="row">{nameOf(scopes, r.scopeId)}</th>
                    <td>{nameOf(lookups.items, r.itemId)}</td>
                    {lookups.tiers.map((t) => (
                      <td key={t.id}>
                        <input
                          type="number"
                          min={1}
                          max={99}
                          style={{ width: '5rem' }}
                          aria-label={`${label} ${t.name} quantity`}
                          value={r.cells[t.id]?.qty ?? ''}
                          onChange={(e) => setCell(kind, r.key, t.id, { qty: e.target.value })}
                        />
                        <input
                          aria-label={`${label} ${t.name} quality note`}
                          placeholder="Quality note"
                          maxLength={200}
                          value={r.cells[t.id]?.note ?? ''}
                          onChange={(e) => setCell(kind, r.key, t.id, { note: e.target.value })}
                        />
                      </td>
                    ))}
                    <td>
                      <button
                        type="button"
                        className="btn small secondary"
                        onClick={() => setRows((all) => ({ ...all, [kind]: all[kind].filter((x) => x.key !== r.key) }))}
                      >
                        Remove<span className="visually-hidden"> {label}</span>
                      </button>
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
        <div className="row">
          <label htmlFor={`${uid}-${kind}-scope`}>{kind === 'INTERIOR' ? 'Room type to add' : 'Area to add'}</label>
          <select
            id={`${uid}-${kind}-scope`}
            value={lastPick(kind).scope}
            onChange={(e) => setPick((p) => ({ ...p, [kind]: { ...p[kind], scope: e.target.value } }))}
          >
            <option value="">Choose...</option>
            {scopes.filter((s) => s.active !== false).map((s) => <option key={s.id} value={s.id}>{s.name}</option>)}
          </select>
          <label htmlFor={`${uid}-${kind}-item`}>{kind === 'INTERIOR' ? 'Item to add (interior)' : 'Item to add (exterior)'}</label>
          <select
            id={`${uid}-${kind}-item`}
            value={lastPick(kind).item}
            onChange={(e) => setPick((p) => ({ ...p, [kind]: { ...p[kind], item: e.target.value } }))}
          >
            <option value="">Choose...</option>
            {lookups.items.filter((i) => i.active !== false).map((i) => <option key={i.id} value={i.id}>{i.name}</option>)}
          </select>
          <button type="button" className="btn secondary" onClick={() => addRow(kind)}>
            {kind === 'INTERIOR' ? 'Add interior item' : 'Add exterior item'}
          </button>
        </div>
        {errors[`add:${kind}`] && <span className="error-text" role="alert">{errors[`add:${kind}`]}</span>}
        {kind === 'EXTERIOR' && Object.keys(areaOptions).length > 0 && (
          <div className="table-wrap" role="region" aria-label="Area options" tabIndex={0}>
            <table>
              <caption className="visually-hidden">Area options</caption>
              <thead>
                <tr><th scope="col">Area</th><th scope="col">Optional</th><th scope="col">Optional price</th></tr>
              </thead>
              <tbody>
                {Object.entries(areaOptions).filter(([areaId]) => rows.EXTERIOR.some((r) => r.scopeId === areaId)).map(([areaId, o]) => (
                  <tr key={areaId}>
                    <th scope="row">{nameOf(lookups.areas, areaId)}</th>
                    <td>
                      <input
                        type="checkbox"
                        aria-label={`${nameOf(lookups.areas, areaId)} is optional`}
                        checked={o.optional}
                        onChange={(e) => setAreaOptions((all) => ({ ...all, [areaId]: { ...o, optional: e.target.checked } }))}
                      />
                    </td>
                    <td>
                      <input
                        inputMode="decimal"
                        aria-label={`${nameOf(lookups.areas, areaId)} optional price`}
                        disabled={!o.optional}
                        value={o.price}
                        onChange={(e) => setAreaOptions((all) => ({ ...all, [areaId]: { ...o, price: e.target.value } }))}
                      />
                      {errors[`optional:${areaId}`] && <span className="error-text">{errors[`optional:${areaId}`]}</span>}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </section>
    );
  };

  const priceInput = (key: string, label: string) => (
    <td>
      <input
        inputMode="decimal"
        aria-label={label}
        value={prices[key] ?? ''}
        onChange={(e) => setPrices((p) => ({ ...p, [key]: e.target.value }))}
        {...(errors[`price:${key}`] ? { 'aria-invalid': true as const } : {})}
      />
      {errors[`price:${key}`] && <span className="error-text">{errors[`price:${key}`]}</span>}
    </td>
  );

  return (
    <section data-state={hasErrors ? 'error' : 'default'} aria-label={`Edit package: ${hasErrors ? 'error' : 'default'} state`}>
      <h1>{title}</h1>
      {hasErrors && (
        <div className="alert error" role="alert">
          <div>
            {missing ? (
              <>
                <strong>Cannot publish.</strong> Missing:
                <ul>{missing.map((m) => <li key={m}>{m}</li>)}</ul>
              </>
            ) : (
              <>
                <strong>Something went wrong.</strong> {failure ?? 'Check the highlighted fields.'}
                {otherErrors.length > 0 && <ul>{otherErrors.map(([k, v]) => <li key={k}>{v}</li>)}</ul>}
              </>
            )}
          </div>
        </div>
      )}
      <form onSubmit={onSubmit} className="stack" noValidate>
        <section className="card">
          <h2>Basics</h2>
          <label htmlFor="pk-n">Name</label>
          <input id="pk-n" value={name} onChange={(e) => setName(e.target.value)} {...fieldError('name', 'n')} />
          {errText('name', 'n')}
          <label htmlFor="pk-c">Collection</label>
          <select id="pk-c" value={collection} onChange={(e) => setCollection(e.target.value)} {...fieldError('collection', 'c')}>
            {COLLECTIONS.map((c) => <option key={c} value={c}>{c}</option>)}
          </select>
          {errText('collection', 'c')}
          <label htmlFor="pk-r">Default rooms included (N)</label>
          <input id="pk-r" type="number" min={1} value={defaultRooms} onChange={(e) => setDefaultRooms(e.target.value)} {...fieldError('defaultRooms', 'r')} />
          {errText('defaultRooms', 'r')}
          <label htmlFor="pk-m">Maximum rooms</label>
          <input id="pk-m" type="number" value={maxRooms} onChange={(e) => setMaxRooms(e.target.value)} {...fieldError('maxRooms', 'm')} />
          {errText('maxRooms', 'm')}
          <label htmlFor="pk-d">Description</label>
          <textarea id="pk-d" rows={3} value={description} onChange={(e) => setDescription(e.target.value)} {...fieldError('description', 'd')} />
          {errText('description', 'd')}
          <label htmlFor="pk-i">Image URL</label>
          <input id="pk-i" value={imageUrl} onChange={(e) => setImageUrl(e.target.value)} {...fieldError('imageUrl', 'i')} />
          {errText('imageUrl', 'i')}
          <label htmlFor="pk-a">Image alt text</label>
          <input id="pk-a" value={imageAlt} onChange={(e) => setImageAlt(e.target.value)} {...fieldError('imageAlt', 'a')} />
          {errText('imageAlt', 'a')}
        </section>

        <section className="card">
          <h2>Prices per part and tier</h2>
          <div className="table-wrap" role="region" aria-label="Prices by part and tier" tabIndex={0}>
            <table>
              <caption className="visually-hidden">Prices by part and tier</caption>
              <thead>
                <tr>
                  <th scope="col">Part</th>
                  {lookups.tiers.map((t) => <th scope="col" key={t.id}>{t.name}</th>)}
                </tr>
              </thead>
              <tbody>
                <tr>
                  <th scope="row">Interior (includes default rooms)</th>
                  {lookups.tiers.map((t) => <PriceCell key={t.id}>{priceInput(`INTERIOR:${t.id}`, `Interior ${t.name} price`)}</PriceCell>)}
                </tr>
                <tr>
                  <th scope="row">Extra room price (per additional room)</th>
                  {lookups.tiers.map((t) => <PriceCell key={t.id}>{priceInput(`EXTRA:${t.id}`, `Extra room ${t.name} price`)}</PriceCell>)}
                </tr>
                <tr>
                  <th scope="row">Exterior</th>
                  {lookups.tiers.map((t) => <PriceCell key={t.id}>{priceInput(`EXTERIOR:${t.id}`, `Exterior ${t.name} price`)}</PriceCell>)}
                </tr>
              </tbody>
            </table>
          </div>
          <p className="small muted">Prices are in dollars. A change adds a new price version that takes effect immediately.</p>
        </section>

        {itemsTable('INTERIOR')}
        {itemsTable('EXTERIOR')}

        <section className="card">
          <h2>Add-ons and season</h2>
          <p>
            Allowed add-ons: {allowedAddOns.length > 0 ? allowedAddOns.map((a) => nameOf(lookups.items, a.catalogItemId)).join(', ') : 'none'}.
            {' '}Window: {windowLabel(lookups.seasons, seasonWindowId || null)}.
          </p>
          <label htmlFor="pk-w">Season window</label>
          <select id="pk-w" value={seasonWindowId} onChange={(e) => setSeasonWindowId(e.target.value)} {...fieldError('seasonWindowId', 'w')}>
            <option value="">Not set</option>
            {windowForCollection.map((s) => <option key={s.id} value={s.id}>{`${s.collection} ${s.year}: ${windowLabel([s], s.id)}`}</option>)}
          </select>
          {errText('seasonWindowId', 'w')}
          <label htmlFor="pk-s">Status</label>
          <select id="pk-s" value={status} onChange={(e) => setStatus(e.target.value)} disabled={detail?.status === 'RETIRED'}>
            <option value="DRAFT" disabled={detail?.status !== 'DRAFT' && detail !== null}>Draft</option>
            <option value="PUBLISHED" disabled={detail?.status === 'RETIRED'}>Published</option>
            <option value="RETIRED" disabled={detail?.status !== 'PUBLISHED'}>Retired</option>
          </select>
        </section>

        <button className="btn" type="submit" disabled={saving}>
          {saving ? 'Saving...' : status === 'PUBLISHED' && detail?.status !== 'PUBLISHED' ? 'Save and publish' : 'Save'}
        </button>
        {savedVersion !== null && (
          <div className="alert success" role="status" tabIndex={-1}>
            <div>Saved as version {savedVersion}. Published packages need prices for every tier and part. <Link to="/admin/packages">Back</Link></div>
          </div>
        )}
      </form>
      <p className="small" style={{ marginTop: '1rem' }}>Next: <Link to="/admin/items">Catalog items</Link> &middot; <Link to="/admin/packages">Packages</Link></p>
    </section>
  );
}

function PriceCell({ children }: { children: React.ReactNode }) {
  return <>{children}</>;
}
