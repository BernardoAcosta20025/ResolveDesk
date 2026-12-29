interface ResolveDeskLogoProps {
  variant?: 'dark-icon' | 'primary-icon';
  size?: 'sm' | 'md';
}

export function ResolveDeskLogo({
  variant = 'dark-icon',
  size = 'md',
}: ResolveDeskLogoProps) {
  const iconContainerClasses =
    variant === 'primary-icon'
      ? 'bg-primary text-on-primary'
      : 'bg-navy-dark text-on-navy-dark';

  const brandTextClasses =
    variant === 'primary-icon' ? 'text-on-navy-dark' : 'text-on-surface';

  const boxSizeClasses = size === 'sm' ? 'h-8 w-8' : 'h-9 w-9';

  return (
    <div className="inline-flex items-center gap-3">
      <span
        className={`inline-flex shrink-0 items-center justify-center rounded-sm ${boxSizeClasses} ${iconContainerClasses}`}
      >
        <svg
          className="h-5 w-5"
          viewBox="0 0 24 24"
          fill="none"
          aria-hidden="true"
        >
          <path
            d="M4 6.5C4 5.11929 5.11929 4 6.5 4H17.5C18.8807 4 20 5.11929 20 6.5V14.5C20 15.8807 18.8807 17 17.5 17H9L4 20V6.5Z"
            stroke="currentColor"
            strokeWidth="2"
            strokeLinejoin="round"
          />
          <path
            d="M8.5 10.5L11 13L15.5 8.5"
            stroke="#EAB308"
            strokeWidth="2"
            strokeLinecap="round"
            strokeLinejoin="round"
          />
        </svg>
      </span>
      <span
        className={`text-headline-md tracking-tight ${brandTextClasses}`}
      >
        ResolveDesk
      </span>
    </div>
  );
}
