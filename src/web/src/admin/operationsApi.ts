import { STAFF_SESSION_KEY } from './StaffSignIn';

export interface Money {
  amount: number;
  minor: number;
  currency: string;
}

export interface BookingDto {
  orderId: string;
  orderNumber: string;
  locationId: string | null;
  locationName: string | null;
  customer: { name: string; phone: string | null; email: string | null; masked: boolean };
  home: string;
  address: string;
  packageAndScope: string;
  serviceDate: string | null;
  status: string;
  staffNote: string | null;
  items: string[];
  total: Money | null;
  isGift: boolean;
}

export interface OrderDetailDto {
  order: BookingDto;
  lines: { description: string; tier: string; scope: string; price: Money | null; total: Money | null; items: string[] }[];
  refunded: Money | null;
  refundable: Money | null;
  giftSent: boolean;
  refunds: { id: string; amount: Money; reason: string; at: string }[];
  openRequests: string[];
}

export interface CapacityCellDto {
  date: string;
  booked: number;
  capacity: number;
  full: boolean;
}

export interface CapacityGridDto {
  locationId: string;
  locationName: string;
  rows: { postalCode: string; cells: CapacityCellDto[] }[];
}

export interface SpecialtyDto {
  id: string;
  reference: string;
  customer: string;
  what: string;
  detail: string;
  status: 'NEEDS_QUOTE' | 'QUOTED';
  quote: Money | null;
  locationId: string | null;
  locationName: string | null;
}

export type Failure =
  | { kind: 'forbidden' }
  | { kind: 'unauthenticated' }
  | { kind: 'notfound' }
  | { kind: 'invalid'; errors: Record<string, string> }
  | { kind: 'rule'; code: string; message: string };

export type Result<T> = { kind: 'ok'; value: T } | Failure;

export function staffSession(): { accessToken?: string; roles?: string[]; locationIds?: string[] } {
  for (const key of [STAFF_SESSION_KEY, 'spark.session']) {
    try {
      const s = JSON.parse(sessionStorage.getItem(key) ?? 'null') as { accessToken?: string; roles?: string[]; locationIds?: string[] } | null;
      if (s?.accessToken) return s;
    } catch {
      /* ignore malformed storage */
    }
  }
  return {};
}

export async function call<T>(method: string, path: string, body?: unknown): Promise<Result<T>> {
  const token = staffSession().accessToken;
  if (!token) return { kind: 'unauthenticated' };
  const res = await fetch(path, {
    method,
    headers: { Authorization: `Bearer ${token}`, Accept: 'application/json', ...(body ? { 'Content-Type': 'application/json' } : {}) },
    body: body ? JSON.stringify(body) : undefined,
  });
  let json: unknown;
  try {
    json = await res.json();
  } catch {
    json = null;
  }
  const j = (json ?? {}) as Record<string, unknown>;
  if (res.status >= 200 && res.status < 300) return { kind: 'ok', value: json as T };
  if (res.status === 401) return { kind: 'unauthenticated' };
  if (res.status === 403) return { kind: 'forbidden' };
  if (res.status === 404) return { kind: 'notfound' };
  if (res.status === 400) return { kind: 'invalid', errors: (j.errors ?? {}) as Record<string, string> };
  if (res.status === 409 || res.status === 422) return { kind: 'rule', code: String(j.code ?? ''), message: String(j.message ?? '') };
  throw new Error(`Unexpected status ${res.status}`);
}

export const dollars = (m: Money | null | undefined) => (m ? `$${m.amount.toLocaleString('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 })}` : '');

export const shortDate = (iso: string) => new Date(`${iso}T12:00:00`).toLocaleDateString('en-US', { month: 'short', day: 'numeric' });

export const STATUS_LABEL: Record<string, string> = { CONFIRMED: 'Confirmed', IN_PROGRESS: 'In progress', COMPLETED: 'Completed' };

/** Shared by every page: renders the same loading, forbidden and error shells. */
export type PageState<T> = { kind: 'loading' } | { kind: 'error' } | { kind: 'ok'; value: T } | Exclude<Failure, { kind: 'notfound' | 'invalid' | 'rule' }> | { kind: 'notfound' };
