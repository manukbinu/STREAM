// The application's TypeScript imports its neighbours without a file extension (`from './color'`), as the Angular compiler wants. Importing this
// file first lets Node's type stripping find the `.ts` files, so a test can run the engine's own pure modules (src/app/theme/*.ts) instead of a copy.

import { registerHooks } from 'node:module';

registerHooks({
  resolve(specifier, context, nextResolve) {
    if (/^\.\.?\//.test(specifier) && !/\.[a-z]+$/i.test(specifier)) {
      try {
        return nextResolve(`${specifier}.ts`, context);
      } catch {
        // fall through to the normal resolution and its error
      }
    }
    return nextResolve(specifier, context);
  },
});
