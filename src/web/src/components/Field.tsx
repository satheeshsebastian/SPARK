import type { InputHTMLAttributes, ReactNode } from 'react';

export interface FieldProps extends Omit<InputHTMLAttributes<HTMLInputElement>, 'id' | 'children'> {
  id: string;
  label: string;
  hint?: string;
  /** When set the field is invalid and the message is announced (role=alert) and linked via aria-describedby. */
  error?: string;
  /** Render a custom control (select, textarea) instead of an input; receives the ARIA props to spread. */
  render?: (aria: { id: string; 'aria-invalid'?: true; 'aria-describedby'?: string }) => ReactNode;
}

/** Labelled form field: visible label, optional hint, announced error. Shared by all forms (AC-099). */
export function Field({ id, label, hint, error, render, ...input }: FieldProps) {
  const hintId = hint ? `${id}-h` : undefined;
  const errorId = error ? `${id}-e` : undefined;
  const describedBy = [hintId, errorId].filter(Boolean).join(' ') || undefined;
  const aria = { id, 'aria-invalid': error ? (true as const) : undefined, 'aria-describedby': describedBy };
  return (
    <div className="field">
      <label htmlFor={id}>{label}</label>
      {render ? render(aria) : <input {...input} {...aria} />}
      {hint && (
        <span className="hint" id={hintId}>
          {hint}
        </span>
      )}
      {error && (
        <span className="error-text" id={errorId} role="alert">
          {error}
        </span>
      )}
    </div>
  );
}
