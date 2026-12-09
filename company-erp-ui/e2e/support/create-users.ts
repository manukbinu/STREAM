import { spawn } from 'node:child_process';
import { resolve } from 'node:path';
import { USERS, type TestUser } from './users';

// Playwright loads these files as CommonJS, so `__dirname` is there: e2e/support -> the repository root.
const repository = resolve(__dirname, '../../..');
const migrator = resolve(repository, 'CompanyERP/Tools/CompanyERP.DbMigrator');

/**
 * Creates or resets one user with the migrator's development-only `create-user` command: it sets the password (from the environment, never
 * the command line), the flags and the roles, clears any lockout, and does nothing else. It refuses to run outside development.
 */
export function createUser(user: TestUser, password: string): Promise<void> {
  const args = ['run', '--no-launch-profile', '--project', migrator, '--', 'create-user', '--username', user.username, '--display-name', user.displayName, '--email', user.email];
  for (const role of user.roles) {
    args.push('--role', role);
  }
  if (user.mustChangePassword) {
    args.push('--must-change-password');
  }
  if (user.allCompanies) {
    args.push('--all-companies');
  }

  return new Promise((resolvePromise, reject) => {
    const child = spawn('dotnet', args, {
      cwd: repository,
      env: { ...process.env, ERP_NEW_USER_PASSWORD: password, DOTNET_ENVIRONMENT: 'Development', ASPNETCORE_ENVIRONMENT: 'Development' },
      stdio: ['ignore', 'pipe', 'pipe'],
    });

    let output = '';
    child.stdout.on('data', (chunk: Buffer) => (output += chunk.toString()));
    child.stderr.on('data', (chunk: Buffer) => (output += chunk.toString()));
    child.on('error', reject);
    child.on('exit', (code) => (code === 0 ? resolvePromise() : reject(new Error(`create-user ${user.username} failed (${code}):\n${output}`))));
  });
}

/** Puts every test user back as a run starts: the right password, the right flags, no lockout. */
export async function createAllUsers(password: string): Promise<void> {
  for (const user of Object.values(USERS)) {
    await createUser(user, password);
  }
}
