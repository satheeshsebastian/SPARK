import type { DetailPart, DetailTier, PackageDetailData } from '../pages/PackageDetail';
import { formatMoney } from '../pages/Packages';

interface Row {
  key: string;
  area: string;
  item: string;
  unit: string;
  perTier: Map<string, { quantity: number; note: string | null }>;
}

/** One row per catalog item and area, so quantities and quality notes can be compared across the tiers (AC-040). */
export function itemRows(detail: PackageDetailData): Row[] {
  const rows: Row[] = [];
  for (const part of detail.parts) {
    const label = part.kind === 'INTERIOR' ? 'Interior' : 'Exterior';
    for (const scope of part.scopes) {
      for (const item of scope.items) {
        rows.push({
          key: `${part.kind}-${scope.refId}-${item.catalogItemId}`,
          area: `${label}: ${scope.name}${scope.optional ? ' (optional area)' : ''}`,
          item: item.name,
          unit: item.unit,
          perTier: new Map(item.perTier.map((t) => [t.tierId, { quantity: t.quantity, note: t.qualityNote }])),
        });
      }
    }
  }
  return rows;
}

const priceOf = (part: DetailPart | undefined, tier: DetailTier) => part?.prices.find((p) => p.tierId === tier.id);

/**
 * SCR-015 tier comparison: a card per tier with its part prices, extra-room price, description and quality notes, the item
 * quantities per tier, and the tier choice. Figures are catalog data; the payable price comes from the server quote (AC-040, AC-043).
 */
export function TierComparison({ detail, tierId, onChange }: { detail: PackageDetailData; tierId: string; onChange: (tierId: string) => void }) {
  const interior = detail.parts.find((p) => p.kind === 'INTERIOR');
  const exterior = detail.parts.find((p) => p.kind === 'EXTERIOR');
  const rows = itemRows(detail);

  return (
    <>
      <div className="grid cols-3">
        {detail.tiers.map((t) => {
          const ip = priceOf(interior, t);
          const ep = priceOf(exterior, t);
          return (
            <div className="card" key={t.id}>
              <h2>{t.name}</h2>
              {ip && <p className="price">{formatMoney(ip.basePrice)} <span className="small muted">interior</span></p>}
              {ep && <p className="price">{formatMoney(ep.basePrice)} <span className="small muted">exterior</span></p>}
              {ip?.extraRoomPrice != null && <p className="small">Extra room {formatMoney(ip.extraRoomPrice)}</p>}
              {t.description && <p className="small">{t.description}</p>}
              {t.qualityRules && <p className="small muted">{t.qualityRules}</p>}
            </div>
          );
        })}
      </div>

      <section className="card">
        <h2>Item quantities per tier</h2>
        {rows.length === 0 ? (
          <p className="muted">No items are listed for this package yet.</p>
        ) : (
          <div className="table-wrap" role="region" aria-label="Items and quantities per service tier" tabIndex={0}>
            <table>
              <caption className="visually-hidden">Items and quantities per service tier</caption>
              <thead>
                <tr>
                  <th scope="col">Part and area</th>
                  <th scope="col">Catalog item</th>
                  {detail.tiers.map((t) => (
                    <th scope="col" key={t.id}>{t.name}</th>
                  ))}
                </tr>
              </thead>
              <tbody>
                {rows.map((r) => (
                  <tr key={r.key}>
                    <th scope="row">{r.area}</th>
                    <td>{r.item}{r.unit ? <span className="small muted"> ({r.unit})</span> : null}</td>
                    {detail.tiers.map((t) => {
                      const c = r.perTier.get(t.id);
                      return (
                        <td key={t.id}>
                          {c ? c.quantity : <span aria-label="not included">-</span>}
                          {c?.note && <div className="small muted">{c.note}</div>}
                        </td>
                      );
                    })}
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </section>

      <fieldset className="card">
        <legend>Service tier</legend>
        <div className="row">
          {detail.tiers.map((t) => (
            <label key={t.id}>
              <input type="radio" name="tier" value={t.id} checked={tierId === t.id} onChange={() => onChange(t.id)} /> {t.name}
            </label>
          ))}
        </div>
        <p className="small muted">The tier changes item quantity and quality, and the part prices below.</p>
      </fieldset>
    </>
  );
}
