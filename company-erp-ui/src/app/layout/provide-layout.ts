import { EnvironmentProviders, inject, makeEnvironmentProviders, provideAppInitializer } from '@angular/core';
import { TitleStrategy } from '@angular/router';
import { AppTitleStrategy } from './app-title-strategy';
import { AppearanceSync } from './appearance/appearance-sync';

/** What the shell needs running from the start, whichever page is shown: the appearance follows the signed-in person, and the tab has a title. */
export function provideLayout(): EnvironmentProviders {
  return makeEnvironmentProviders([
    { provide: TitleStrategy, useExisting: AppTitleStrategy },
    provideAppInitializer(() => {
      inject(AppearanceSync);
    }),
  ]);
}
