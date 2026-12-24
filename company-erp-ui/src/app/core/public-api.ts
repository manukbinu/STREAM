// The application core, imported as '@erp/core': authentication, authorization, the menu, the working context, the preferences and the
// HTTP plumbing they share. It knows the shared library (`@erp/ui`) and nothing of layout or features.

export { AUTH_CHANNEL, type AuthChannel, type AuthMessage } from './auth/auth-channel';
export { authenticatedGuard, guestGuard, passwordChangeGuard, permissionGuard } from './auth/auth-guards';
export type {
  AuthEvent,
  AuthStatus,
  ChangePasswordResult,
  SessionNotice,
  SessionResponse,
  SignInRequest,
  SignInResult,
  SignOutReason,
  SignedInUser,
} from './auth/auth-models';
export { AuthService } from './auth/auth-service';
export { HOME_URL, returnQuery, safeReturnUrl } from './auth/return-url';
export { SessionRouter } from './auth/session-router';

export { PermissionStore, type MyPermissions, type PermissionStatus } from './authz/permission-store';

export {
  EMPTY_CONTEXT,
  NO_SELECTION,
  type ContextLevel,
  type ContextLoadState,
  type ContextOption,
  type ContextSelection,
  type ContextView,
  type PeriodOption,
  type PeriodStatus,
} from './context/context-models';
export { LOCAL_MANUFACTURE, approvalName, type ApprovalDetail } from './reference/approvals';
export { CountryDirectory, type CountryOption } from './reference/country-directory';
export {
  MANUFACTURERS_AT_A_TIME,
  ManufacturerSearch,
  manufacturerLabel,
  manufacturerLookupOption,
  manufacturerSelectOption,
  type ManufacturerChoice,
} from './reference/manufacturer-search';
export { CurrencyRates } from './reference/currency-rates';
export { EmirateDirectory } from './reference/emirate-directory';
export { supplierLabel } from './reference/supplier-label';
export { PERIOD_STATUSES, periodStatusPresentation, readPeriodStatus, type StatusPresentation } from './context/period-status';
export { isSelectable, proposePeriod, todayOf } from './context/period-proposal';
export {
  WorkingContextApi,
  type ContextChoice,
  type ContextOptionsResponse,
  type ContextPart,
  type ContextRef,
  type PeriodRef,
  type PeriodStatusWire,
  type WorkingContextResponse,
} from './context/working-context-api';
export { CONTEXT_STORAGE, WorkingContextStore, type ContextChangeResult, type ContextStorage } from './context/working-context-store';

export { INBOX_POLL_MS, InboxStore, type InboxNotification } from './inbox/inbox-store';

export { ITEM_CREATOR, type ItemCreator, type MadeItem, type NewItemRequest } from './links/item-creator';
export { MAIL_ACCOUNT_PAGE } from './links/mail-account-page';

export { MailAccountApi, type MailAccount, type MailMode, type SaveMailAccountInput } from './mail/mail-account-api';
export { STALE_WORDS as STALE_MAIL_WORDS, isStaleMail, mailFailureText, needsMailSetup } from './mail/mail-words';

export { ApiError, type FieldErrors } from './http/api-error';
export { API_PREFIX, ErpHeaders } from './http/api-paths';
export { FileDownloads, fileNameFrom, type DownloadParams, type DownloadedFile } from './http/file-downloads';

export { NavigationService, type NavigationKind, type NavigationNode, type NavigationResponse, type NavigationStatus } from './navigation/navigation-service';

export {
  PREFERENCE_KEYS,
  PreferencesService,
  type AppearanceState,
  type PreferenceKey,
  type PreferenceValues,
} from './preferences/preferences-service';

export { provideCore } from './provide-core';

export { BrandingService, DEFAULT_BRANDING, EMPTY_LOGIN_PAGE, type Branding, type LoginPageBranding } from './branding/branding-service';
