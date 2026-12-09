import { randomBytes } from 'node:crypto';
import { createAllUsers } from './support/create-users';

/**
 * Runs once before the tests: chooses this run's password and creates the test users. The password is random, lives only in this
 * process and the workers it starts, and is never printed.
 */
export default async function globalSetup(): Promise<void> {
  const password = `${randomBytes(18).toString('base64url')}-Aa1`;
  process.env['E2E_PASSWORD'] = password;
  await createAllUsers(password);
}
