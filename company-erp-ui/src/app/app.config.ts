import { ApplicationConfig, Injector, inject, provideBrowserGlobalErrorListeners } from '@angular/core';
import { provideRouter } from '@angular/router';
import { ITEM_CREATOR, MAIL_ACCOUNT_PAGE, provideCore, type ItemCreator } from '@erp/core';
import { provideTheme } from '@erp/theme';
import { provideLayout } from './layout/provide-layout';
import { routes } from './app.routes';

/**
 * The window an item is added in, for a screen of another feature that has to ask for one (the import of an RFQ makes the items its file names, one window after
 * another). A feature never imports another, so it asks through `ITEM_CREATOR` and the root, which may, answers it (docs/adr/0053). The Procurement code is
 * fetched when the first window is asked for, not before: it is not part of the first load.
 */
export function itemCreatorOfRoot(): ItemCreator {
  const injector = inject(Injector);
  return { create: async (request) => (await import('./features/procurement/items/item-creator')).createItem(injector, request) };
}

/**
 * The page where a person sets up their own mail is Settings', and Operations shows it under Settings, Mail Configuration too (docs/adr/0054). Operations asks for it through
 * `MAIL_ACCOUNT_PAGE`; it is fetched when either menu opens it, not before.
 */
export const mailAccountPageOfRoot = () => import('./features/settings/mail-account/mail-account-page').then((module) => module.MailAccountPage);

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideCore(),
    provideRouter(routes),
    provideTheme(),
    provideLayout(),
    { provide: ITEM_CREATOR, useFactory: itemCreatorOfRoot },
    { provide: MAIL_ACCOUNT_PAGE, useValue: mailAccountPageOfRoot },
  ],
};
