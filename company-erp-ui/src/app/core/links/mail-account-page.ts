import { InjectionToken, type Type } from '@angular/core';

/**
 * The page where a person sets up their own mail, for a menu of another feature that shows it too. The page belongs to Settings (open to everybody, so that anybody who
 * sends mail as themselves can find it) and is also a menu of Operations, Settings, Mail Configuration (docs/adr/0054). A feature never imports another feature, so
 * Operations asks for the page through this token and the application's root, which may import features, answers it with a lazy `import()`: the page is fetched when it is
 * opened, from either menu, and is the same page.
 */
export const MAIL_ACCOUNT_PAGE = new InjectionToken<() => Promise<Type<unknown>>>('MAIL_ACCOUNT_PAGE');
