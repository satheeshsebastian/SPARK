import { useEffect, useState, type FormEvent } from 'react';
import { Link, useParams } from 'react-router-dom';
import { GiftFieldErrors } from './GiftPurchase';
import { LoadingState } from './Profile';

/** Where the gifted package can be booked, for an address ZIP (`GET /gifts/{token}?zip=`). */
export interface RedeemServiceArea {
  serviceable: boolean;
  locationName: string | null;
  dates: string[];
}

/** What the recipient sees when opening a valid gift link (`GET /gifts/{token}`). */
export interface GiftRedeemView {
  senderName: string | null;
  recipientName: string | null;
  packageName: string;
  season: string;
  year: number;
  scope: string;
  tier: string | null;
  rooms: number | null;
  message: string | null;
  needsRoomTypes: boolean;
  roomTypes: { id: string; name: string }[];
  serviceArea: RedeemServiceArea | null;
}

export interface RedeemRequest {
  address: { street: string; city: string; zip: string };
  roomTypes: string[];
  date: string;
}

export interface GiftBooked {
  serviceDate: string;
  locationName: string;
}

/** The link is unknown, expired or already redeemed (404 or 410). */
export class GiftLinkError extends Error {}

/** The address or date was refused (422): outside the service area or the date is no longer free. */
export class RedeemRejected extends Error {
  constructor(message: string, public readonly code: string) {
    super(message);
  }
}

export interface GiftRedeemApi {
  open: (token: string, zip?: string) => Promise<GiftRedeemView>;
  redeem: (token: string, request: RedeemRequest) => Promise<GiftBooked>;
}

export const defaultGiftRedeemApi: GiftRedeemApi = {
  async open(token, zip) {
    const query = zip ? `?zip=${encodeURIComponent(zip)}` : '';
    const res = await fetch(`/api/v1/gifts/${encodeURIComponent(token)}${query}`, { headers: { Accept: 'application/json' } });
    if (res.status === 404 || res.status === 410) throw new GiftLinkError();
    if (!res.ok) throw new Error('Could not load your gift');
    return (await res.json()) as GiftRedeemView;
  },
  async redeem(token, request) {
    const res = await fetch(`/api/v1/gifts/${encodeURIComponent(token)}/redeem`, {
      method: 'POST',
      headers: { Accept: 'application/json', 'Content-Type': 'application/json' },
      body: JSON.stringify(request),
    });
    const body = (await res.json().catch(() => ({}))) as { errors?: Record<string, string>; message?: string; code?: string };
    if (res.status === 404 || res.status === 410) throw new GiftLinkError();
    if (res.status === 400 && body.errors) throw new GiftFieldErrors(body.errors);
    if (res.status === 422) throw new RedeemRejected(body.message ?? 'That booking is not possible.', body.code ?? 'REJECTED');
    if (!res.ok) throw new Error(body.message ?? 'Could not book your gift');
    return body as unknown as GiftBooked;
  },
};

const ZIP = /^\d{5}(-\d{4})?$/;

/** Formats a `yyyy-mm-dd` date as "Sat, Apr 3, 2027" without a time-zone shift. */
export function formatServiceDate(iso: string): string {
  const [y, m, d] = iso.split('-').map(Number);
  return new Date(y, m - 1, d).toLocaleDateString('en-US', { weekday: 'short', month: 'short', day: 'numeric', year: 'numeric' });
}

type View = { view: 'loading' } | { view: 'invalid' } | { view: 'failed' } | { view: 'ready'; gift: GiftRedeemView };

function InvalidLink() {
  return (
    <section data-state="invalid" aria-label="Redeem a gift: invalid state">
      <div className="card" style={{ maxWidth: 640, margin: 'auto' }}>
        <h1>This gift link cannot be used</h1>
        <div className="alert error" role="alert">The link is invalid, expired or already redeemed. No booking was created.</div>
        <p>Need help? <Link to="/storefront">Contact support</Link></p>
      </div>
    </section>
  );
}

/** SCR-026 Redeem a gift (states: default, invalid, outofarea, loading). AC-075 books the gift; AC-076 shows an error for a bad link. */
export function GiftRedeem({ api = defaultGiftRedeemApi }: { api?: GiftRedeemApi }) {
  const { token = '' } = useParams();
  const [state, setState] = useState<View>({ view: 'loading' });
  const [street, setStreet] = useState('');
  const [city, setCity] = useState('');
  const [zip, setZip] = useState('');
  const [checked, setChecked] = useState<{ zip: string; area: RedeemServiceArea | null } | null>(null);
  const [date, setDate] = useState('');
  const [picked, setPicked] = useState<string[]>([]);
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [failure, setFailure] = useState('');
  const [busy, setBusy] = useState(false);
  const [booked, setBooked] = useState<GiftBooked | null>(null);

  useEffect(() => {
    let cancelled = false;
    api.open(token).then(
      (gift) => {
        if (cancelled) return;
        setPicked(Array(gift.needsRoomTypes ? (gift.rooms ?? 1) : 0).fill(''));
        setState({ view: 'ready', gift });
      },
      (e) => !cancelled && setState({ view: e instanceof GiftLinkError ? 'invalid' : 'failed' }),
    );
    return () => {
      cancelled = true;
    };
  }, [api, token]);

  useEffect(() => {
    const z = zip.trim();
    if (state.view !== 'ready' || !ZIP.test(z)) return;
    let cancelled = false;
    api.open(token, z.slice(0, 5)).then(
      (gift) => {
        if (cancelled) return;
        setChecked({ zip: z, area: gift.serviceArea });
        setDate(gift.serviceArea?.dates[0] ?? '');
      },
      (e) => {
        if (cancelled) return;
        setChecked({ zip: z, area: null });
        if (e instanceof GiftLinkError) setState({ view: 'invalid' });
      },
    );
    return () => {
      cancelled = true;
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps -- only a changed ZIP re-checks the area
  }, [zip, token, api]);

  if (state.view === 'loading') return <LoadingState label="Redeem a gift: loading state" text="Loading your gift..." />;
  if (state.view === 'invalid') return <InvalidLink />;
  if (state.view === 'failed') {
    return (
      <section data-state="error" aria-label="Redeem a gift: error state">
        <div className="alert error" role="alert">We could not load your gift. Please try again.</div>
      </section>
    );
  }

  const gift = state.gift;
  const area = checked !== null && checked.zip === zip.trim() ? checked.area : null;
  const checking = ZIP.test(zip.trim()) && checked?.zip !== zip.trim();
  const outOfArea = area !== null && !area.serviceable;
  const served = area !== null && area.serviceable;
  const heading = gift.recipientName ? `${gift.recipientName}, you received a gift!` : 'You received a gift!';
  const summary = [gift.tier ? `${gift.season} ${gift.year} - ${gift.tier}` : `${gift.season} ${gift.year}`, gift.needsRoomTypes && gift.rooms ? `interior: ${gift.rooms} ${gift.rooms === 1 ? 'room' : 'rooms'}` : null]
    .filter(Boolean)
    .join(', ');

  async function submit(e: FormEvent) {
    e.preventDefault();
    const next: Record<string, string> = {};
    if (!street.trim()) next.street = 'Enter the service street address.';
    if (!city.trim()) next.city = 'Enter the city.';
    if (!ZIP.test(zip.trim())) next.zip = 'Enter a US ZIP code.';
    if (gift.needsRoomTypes && picked.some((p) => !p)) next.roomTypes = 'Choose a room type for every room.';
    if (!date) next.date = 'Choose an available date.';
    setErrors(next);
    setFailure('');
    if (Object.keys(next).length > 0) return;
    setBusy(true);
    try {
      setBooked(await api.redeem(token, { address: { street: street.trim(), city: city.trim(), zip: zip.trim() }, roomTypes: gift.needsRoomTypes ? picked : [], date }));
    } catch (err) {
      if (err instanceof GiftLinkError) setState({ view: 'invalid' });
      else if (err instanceof GiftFieldErrors) setErrors(err.errors);
      else setFailure(err instanceof Error ? err.message : 'Could not book your gift');
    } finally {
      setBusy(false);
    }
  }

  return (
    <section data-state={outOfArea ? 'outofarea' : 'default'} aria-label={`Redeem a gift: ${outOfArea ? 'outofarea' : 'default'} state`}>
      <div className="card accent" style={{ maxWidth: 640, margin: 'auto' }}>
        <h1>{heading}</h1>
        <p style={{ marginTop: '.75rem' }}>
          <strong>{gift.packageName}</strong>
          <br />
          {summary}
          {gift.message ? (
            <>
              <br />
              From {gift.senderName ? gift.senderName.split(' ')[0] : 'a friend'}: <em>"{gift.message}"</em>
            </>
          ) : null}
        </p>
        {booked ? (
          <div tabIndex={-1}>
            <div className="alert success" role="status">
              Booked! {formatServiceDate(booked.serviceDate)}. We emailed your booking summary.
            </div>
            <Link className="btn" to="/register">Create an account to track it</Link>
          </div>
        ) : (
          <form onSubmit={submit} noValidate>
            <div className="field">
              <label htmlFor="r-street">
                Service address <span aria-hidden="true">*</span>
                <span className="visually-hidden">(required)</span>
              </label>
              <input id="r-street" name="r-street" type="text" value={street} required aria-invalid={!!errors.street} aria-describedby={errors.street ? 'r-street-err' : undefined} onChange={(e) => setStreet(e.target.value)} />
              {errors.street ? <p id="r-street-err" className="field-error" role="alert">{errors.street}</p> : null}
            </div>
            <div className="grid cols-2">
              <div className="field">
                <label htmlFor="r-city">City</label>
                <input id="r-city" name="r-city" type="text" value={city} aria-invalid={!!errors.city} aria-describedby={errors.city ? 'r-city-err' : undefined} onChange={(e) => setCity(e.target.value)} />
                {errors.city ? <p id="r-city-err" className="field-error" role="alert">{errors.city}</p> : null}
              </div>
              <div className="field">
                <label htmlFor="r-zip">ZIP</label>
                <input id="r-zip" name="r-zip" type="text" inputMode="numeric" value={zip} aria-invalid={!!errors.zip} aria-describedby={errors.zip ? 'r-zip-err' : undefined} onChange={(e) => setZip(e.target.value)} />
                {errors.zip ? <p id="r-zip-err" className="field-error" role="alert">{errors.zip}</p> : null}
              </div>
            </div>
            {checking ? <p className="muted" role="status">Checking your address...</p> : null}
            {outOfArea ? (
              <div className="alert warning" role="status">
                That address is outside our service areas, so a date cannot be chosen. Try another address or contact the sender.
              </div>
            ) : null}
            {served && gift.needsRoomTypes ? (
              <fieldset className="field" aria-describedby={errors.roomTypes ? 'r-rooms-err' : undefined}>
                <legend>Room types</legend>
                {picked.map((value, i) => (
                  <div className="field" key={i}>
                    <label htmlFor={`r-room-${i}`}>Room {i + 1}</label>
                    <select id={`r-room-${i}`} value={value} onChange={(e) => setPicked(picked.map((p, j) => (j === i ? e.target.value : p)))}>
                      <option value="">Choose a room type</option>
                      {gift.roomTypes.map((t) => (
                        <option key={t.id} value={t.id}>{t.name}</option>
                      ))}
                    </select>
                  </div>
                ))}
                {errors.roomTypes ? <p id="r-rooms-err" className="field-error" role="alert">{errors.roomTypes}</p> : null}
              </fieldset>
            ) : null}
            {served ? (
              <>
                <p>
                  <span className="tag success">Serviceable</span> Served by the <strong>{area!.locationName}</strong> crew
                </p>
                <div className="field">
                  <label htmlFor="r-date">Available dates ({area!.locationName} crew)</label>
                  <select id="r-date" name="r-date" value={date} onChange={(e) => setDate(e.target.value)}>
                    {area!.dates.map((d) => (
                      <option key={d} value={d}>{formatServiceDate(d)}</option>
                    ))}
                  </select>
                  {errors.date ? <p className="field-error" role="alert">{errors.date}</p> : null}
                </div>
              </>
            ) : null}
            {failure ? <div className="alert error" role="alert">{failure}</div> : null}
            <button className="btn" type="submit" disabled={busy || checking || outOfArea}>{busy ? 'Booking...' : 'Book my gift'}</button>
          </form>
        )}
      </div>
    </section>
  );
}
