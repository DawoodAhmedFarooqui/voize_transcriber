import { describeError } from '../errors';

interface ErrorBannerProps {
  errorCode: string;
  /** Shown as "Try again" when the same recording can be re-sent. */
  onRetry?: () => void;
  onDismiss?: () => void;
}

export function ErrorBanner({ errorCode, onRetry, onDismiss }: ErrorBannerProps) {
  const { title, detail } = describeError(errorCode);

  return (
    <div className="error-banner" role="alert">
      <div>
        <p className="error-banner__title">{title}</p>
        <p className="error-banner__detail">{detail}</p>
      </div>
      <div className="error-banner__actions">
        {onRetry && (
          <button type="button" className="button button--primary" onClick={onRetry}>
            Try again
          </button>
        )}
        {onDismiss && (
          <button type="button" className="button button--ghost" onClick={onDismiss}>
            Dismiss
          </button>
        )}
      </div>
    </div>
  );
}
