import { Link, Navigate, useNavigate } from 'react-router-dom';
import { Field } from '../components/Field';
import { formatMoney } from './Packages';
import { LoadFailed, PriceSummary, RoomCount, TierChoice, defaultPlanConfigureApi, interiorOf, priceOf, useConfigure, type PlanConfigureApi } from './PlanConfigure';
import { LoadingState } from './Profile';

/** SCR-014 Rooms: count, types and extra-room price (states: default, error). AC-036, AC-037, AC-038. */
export function PlanRooms({ api = defaultPlanConfigureApi }: { api?: PlanConfigureApi }) {
  const s = useConfigure(api);
  const navigate = useNavigate();

  if (s.signedOut) return <Navigate to="/signin" replace />;
  if (s.view === 'loading') return <LoadingState label="Rooms: loading state" text="Loading your rooms..." />;
  if (s.view === 'error' || !s.ctx || !s.draft) return <LoadFailed label="Rooms: error state" retry={s.retry} />;

  const { detail, line } = s.ctx;
  const draft = s.draft;
  const price = priceOf(detail, draft);
  const allowed = interiorOf(detail)?.scopes ?? [];

  if (draft.part === 'ext') {
    return (
      <section aria-label="Rooms: default state">
        <h1>Rooms: count and types</h1>
        <div className="card">
          <p>Interior is not part of this configuration, so there are no rooms to choose.</p>
          <Link className="btn" to={`/plan-builder/${line.id}/configure`}>Change parts</Link>
        </div>
      </section>
    );
  }

  const isError = s.notice?.kind === 'error';

  async function save() {
    if (await s.save()) navigate('/plan-builder');
  }

  return (
    <section aria-label={isError ? 'Rooms: error state' : 'Rooms: default state'}>
      <h1>Rooms: count and types</h1>
      {s.notice && (
        <div className={isError ? 'alert error' : 'alert info'} role={isError ? 'alert' : 'status'}>
          <div>
            <strong>{s.notice.title}</strong> {s.notice.text}
            {isError && <> <Link className="btn small" to="/specialty">Custom quote</Link></>}
          </div>
        </div>
      )}
      <div className="layout-2">
        <div className="stack">
          <RoomCount id="r-rooms" detail={detail} draft={draft} price={price} onStep={s.stepRooms} />

          <fieldset className="card">
            <legend>Room types (choose one per room)</legend>
            {draft.roomTypeIds.map((typeId, i) => {
              const extra = i >= detail.defaultRooms;
              return (
                <div className="row" key={i}>
                  <Field
                    id={`rt${i}`}
                    label={`Room ${i + 1}${extra ? ' (extra)' : ''}`}
                    error={i === 0 ? s.fieldErrors.roomTypeIds : undefined}
                    render={(aria) => (
                      <select
                        {...aria}
                        value={typeId}
                        onChange={(e) => s.patch({ roomTypeIds: draft.roomTypeIds.map((t, j) => (j === i ? e.target.value : t)) })}
                      >
                        {allowed.map((a) => (
                          <option key={a.refId} value={a.refId}>{a.name}</option>
                        ))}
                      </select>
                    )}
                  />
                  <span className="tag">{extra ? `+ ${formatMoney(price.extraRoomPrice)}` : 'included'}</span>
                </div>
              );
            })}
          </fieldset>

          <TierChoice detail={detail} draft={draft} onChange={(tierId) => s.patch({ tierId })} />
        </div>
        <div className="stack">
          <PriceSummary detail={detail} price={price} />
          <button type="button" className="btn" disabled={s.busy} onClick={() => void save()}>Save rooms</button>
        </div>
      </div>
    </section>
  );
}
