import { ApplicationConfig, provideBrowserGlobalErrorListeners } from '@angular/core';
import { provideRouter } from '@angular/router';
import { provideCore } from '@erp/core';
import { provideTheme } from '@erp/theme';
import { provideLayout } from './layout/provide-layout';
import { routes } from './app.routes';

export const appConfig: ApplicationConfig = {
  providers: [provideBrowserGlobalErrorListeners(), provideCore(), provideRouter(routes), provideTheme(), provideLayout()],
};
