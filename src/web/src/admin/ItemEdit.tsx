import { useEffect, useId, useState, type FormEvent } from 'react';
import { Link, useParams } from 'react-router-dom';
import { CATEGORIES, defaultApi, type ItemDto, type ItemsApi, type SaveResult } from './Items';

type Load = { kind: 'loading' } | { kind: 'ready' } | { kind: 'notfound' } | { kind: 'forbidden' } | { kind: 'unauthenticated' } | { kind: 'error' };

/** SCR-052 Edit catalog item (states: default, error). Also used for "New item" when there is no :id. */
export function ItemEdit({ api = defaultApi }: { api?: ItemsApi }) {
  const { id } = useParams();
  const uid = useId();
  const [load, setLoad] = useState<Load>(id ? { kind: 'loading' } : { kind: 'ready' });
  const [sku, setSku] = useState('');
  const [name, setName] = useState('');
  const [category, setCategory] = useState(CATEGORIES[0]);
  const [unit, setUnit] = useState('');
  const [description, setDescription] = useState('');
  const [imageUrl, setImageUrl] = useState('');
  const [imageAlt, setImageAlt] = useState('');
  const [active, setActive] = useState(true);
  const [version, setVersion] = useState<number | null>(null);
  const [saving, setSaving] = useState(false);
  const [saved, setSaved] = useState<ItemDto | null>(null);
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [inUse, setInUse] = useState<{ id: string; name: string }[] | null>(null);
  const [failure, setFailure] = useState<string | null>(null);

  const fill = (i: ItemDto) => {
    setSku(i.sku);
    setName(i.name);
    setCategory(i.category);
    setUnit(i.unit);
    setDescription(i.description ?? '');
    setImageUrl(i.imageUrl ?? '');
    setImageAlt(i.imageAlt ?? '');
    setActive(i.active);
    setVersion(i.version);
  };

  useEffect(() => {
    if (!id) return;
    let cancelled = false;
    api
      .get(id)
      .then((r) => {
        if (cancelled) return;
        if (r.kind === 'ok') {
          fill(r.item);
          setLoad({ kind: 'ready' });
        } else setLoad({ kind: r.kind });
      })
      .catch(() => !cancelled && setLoad({ kind: 'error' }));
    return () => {
      cancelled = true;
    };
  }, [api, id]);

  const apply = (r: SaveResult) => {
    if (r.kind === 'ok') {
      fill(r.item);
      setSaved(r.item);
    } else if (r.kind === 'skuExists') setErrors({ sku: 'An item with this SKU already exists.' });
    else if (r.kind === 'inUse') {
      setInUse(r.packages);
      setActive(true);
    } else if (r.kind === 'invalid') setErrors(r.errors);
    else if (r.kind === 'notfound') setLoad({ kind: 'notfound' });
    else setLoad({ kind: r.kind });
  };

  const onSubmit = async (e: FormEvent) => {
    e.preventDefault();
    setSaved(null);
    setErrors({});
    setInUse(null);
    setFailure(null);
    setSaving(true);
    const input = { sku: sku.trim(), name: name.trim(), category, unit: unit.trim(), description: description.trim(), imageUrl: imageUrl.trim(), imageAlt: imageAlt.trim(), active };
    try {
      apply(id ? await api.update(id, input) : await api.create(input));
    } catch {
      setFailure('We could not save the item. Please try again.');
    } finally {
      setSaving(false);
    }
  };

  if (load.kind === 'loading') {
    return (
      <section data-state="loading" aria-label="Edit item: loading state">
        <div role="status" aria-live="polite" aria-busy="true"><p className="muted">Loading item...</p></div>
      </section>
    );
  }
  if (load.kind !== 'ready') {
    const msg =
      load.kind === 'notfound' ? 'This item no longer exists.'
        : load.kind === 'forbidden' ? 'Only a Central Admin can manage catalog items.'
          : load.kind === 'unauthenticated' ? 'Sign in to manage catalog items.'
            : 'Could not load the item.';
    return (
      <section data-state="error" aria-label="Edit item: error state">
        <div className="alert error" role="alert">
          <div>
            <strong>Something went wrong.</strong> {msg} {load.kind === 'unauthenticated' && <Link to="/staff/signin">Staff sign-in</Link>}{' '}
            <Link to="/admin/items">Back to items</Link>
          </div>
        </div>
      </section>
    );
  }

  const fieldError = (key: string, el: string) => (errors[key] ? { 'aria-invalid': true as const, 'aria-describedby': `${uid}-${el}-e` } : {});
  const errText = (key: string, el: string) => errors[key] && <span className="error-text" id={`${uid}-${el}-e`}>{errors[key]}</span>;
  const hasErrors = Object.keys(errors).length > 0 || inUse !== null || failure !== null;

  return (
    <section data-state={hasErrors ? 'error' : 'default'} aria-label={`Edit item: ${hasErrors ? 'error' : 'default'} state`}>
      <h1>{id ? `Edit catalog item: ${name || sku}` : 'New catalog item'}</h1>
      {hasErrors && (
        <div className="alert error" role="alert">
          <div>
            <strong>Something went wrong.</strong>{' '}
            {inUse ? (
              <>
                409 ITEM_IN_USE. This item is used by published packages: {inUse.map((p) => p.name).join(', ')}. It stays active until those packages are changed.
              </>
            ) : failure ? failure : 'Check the highlighted fields.'}
          </div>
        </div>
      )}
      <form onSubmit={onSubmit} className="card" noValidate>
        <label htmlFor="it-s">SKU</label>
        <input id="it-s" value={sku} onChange={(e) => setSku(e.target.value)} {...fieldError('sku', 's')} />
        {errText('sku', 's')}
        <label htmlFor="it-n">Name</label>
        <input id="it-n" value={name} onChange={(e) => setName(e.target.value)} {...fieldError('name', 'n')} />
        {errText('name', 'n')}
        <label htmlFor="it-c">Category</label>
        <select id="it-c" value={category} onChange={(e) => setCategory(e.target.value)} {...fieldError('category', 'c')}>
          {CATEGORIES.map((c) => <option key={c} value={c}>{c}</option>)}
        </select>
        {errText('category', 'c')}
        <label htmlFor="it-u">Unit</label>
        <input id="it-u" value={unit} onChange={(e) => setUnit(e.target.value)} {...fieldError('unit', 'u')} />
        {errText('unit', 'u')}
        <label htmlFor="it-d">Description</label>
        <textarea id="it-d" rows={3} value={description} onChange={(e) => setDescription(e.target.value)} {...fieldError('description', 'd')} />
        {errText('description', 'd')}
        <label htmlFor="it-i">Image URL</label>
        <input id="it-i" value={imageUrl} onChange={(e) => setImageUrl(e.target.value)} {...fieldError('imageUrl', 'i')} />
        {errText('imageUrl', 'i')}
        <label htmlFor="it-a">Image alt text</label>
        <input id="it-a" value={imageAlt} onChange={(e) => setImageAlt(e.target.value)} {...fieldError('imageAlt', 'a')} />
        {errText('imageAlt', 'a')}
        {id && (
          <div className="field">
            <label htmlFor="it-x">
              <input id="it-x" type="checkbox" checked={active} onChange={(e) => setActive(e.target.checked)} /> Active (clear to retire)
            </label>
          </div>
        )}
        <button className="btn" type="submit" disabled={saving}>{saving ? 'Saving...' : 'Save item'}</button>
        {saved && (
          <div className="alert success" role="status" tabIndex={-1}>
            <div>Saved as version {version}. Confirmed orders keep their snapshot. <Link to="/admin/items">Back to items</Link></div>
          </div>
        )}
      </form>
      <p className="small" style={{ marginTop: '1rem' }}>Next: <Link to="/admin/tiers">Tiers, room types and exterior areas</Link></p>
    </section>
  );
}
