import { useState } from 'react';
import type { ChangeEvent } from 'react';
import { Eye, EyeOff } from 'lucide-react';

interface PasswordInputProps {
  id: string;
  name: string;
  label: string;
  value: string;
  onChange: (event: ChangeEvent<HTMLInputElement>) => void;
  placeholder?: string;
  autoComplete?: string;
  disabled?: boolean;
  required?: boolean;
  maxLength?: number;
  error?: string;
  hint?: string;
}

export function PasswordInput({
  id,
  name,
  label,
  value,
  onChange,
  placeholder,
  autoComplete,
  disabled = false,
  required = false,
  maxLength,
  error,
  hint,
}: PasswordInputProps) {
  const [isVisible, setIsVisible] = useState(false);

  const errorId = `${id}-error`;
  const hintId = `${id}-hint`;
  const describedBy = error ? errorId : hint ? hintId : undefined;

  return (
    <div className="flex w-full flex-col gap-1">
      <label
        htmlFor={id}
        className="text-label-md text-on-surface-subtle"
      >
        {label}
      </label>

      <div className="relative flex items-center">
        <input
          id={id}
          name={name}
          type={isVisible ? 'text' : 'password'}
          value={value}
          onChange={onChange}
          placeholder={placeholder}
          autoComplete={autoComplete}
          disabled={disabled}
          required={required}
          maxLength={maxLength}
          aria-invalid={Boolean(error)}
          aria-describedby={describedBy}
          className={`w-full rounded-sm border bg-surface py-2 pl-3 pr-10 text-body-md text-on-surface placeholder:text-on-surface-muted transition-colors duration-150 ease-state-change focus:outline-none focus:ring-2 disabled:cursor-not-allowed disabled:bg-surface-subtle disabled:opacity-60 ${
            error
              ? 'border-status-sla-breached focus:border-status-sla-breached focus:ring-status-sla-breached/30'
              : 'border-border-subtle focus:border-primary focus:ring-primary'
          }`}
        />

        <button
          type="button"
          onClick={() => setIsVisible((prev) => !prev)}
          disabled={disabled}
          aria-label={isVisible ? `Ocultar ${label.toLowerCase()}` : `Mostrar ${label.toLowerCase()}`}
          aria-pressed={isVisible}
          className="absolute right-1.5 inline-flex h-8 w-8 items-center justify-center rounded-sm text-on-surface-muted transition-colors duration-150 ease-state-change hover:bg-surface-subtle hover:text-on-surface focus:outline-none focus-visible:ring-2 focus-visible:ring-primary disabled:cursor-not-allowed disabled:opacity-50"
        >
          {isVisible ? (
            <EyeOff className="h-4 w-4" aria-hidden="true" />
          ) : (
            <Eye className="h-4 w-4" aria-hidden="true" />
          )}
        </button>
      </div>

      {error ? (
        <p id={errorId} className="text-body-sm text-on-status-sla-breached-bg">
          {error}
        </p>
      ) : hint ? (
        <p id={hintId} className="text-body-sm text-on-surface-muted">
          {hint}
        </p>
      ) : null}
    </div>
  );
}
