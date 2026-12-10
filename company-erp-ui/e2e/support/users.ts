/**
 * The people the end-to-end tests sign in as. They are created fresh by `global-setup.ts` (so a test never depends on what a previous run
 * left behind) with one password per run, which is never written down: it is read from the environment the setup filled in.
 */
export interface TestUser {
  readonly username: string;
  readonly displayName: string;
  readonly email: string;
  /** Role codes; none means the person has no permissions of their own beyond the personal Settings pages. */
  readonly roles: readonly string[];
  readonly mustChangePassword: boolean;
  /** May use every company, present and future (what the first administrator is). Others get companies from an administrator. */
  readonly allCompanies?: boolean;
}

export const USERS = {
  /** Holds the system-administrator role: sees every menu entry. */
  administrator: { username: 'e2e-admin', displayName: 'Ada Admin', email: 'e2e-admin@example.test', roles: ['system-administrator'], mustChangePassword: false, allCompanies: true },
  /** Holds the system-administrator role but has no company of their own: what they may reach is what an administrator gives them. */
  scoped: { username: 'e2e-scoped', displayName: 'Sam Scoped', email: 'e2e-scoped@example.test', roles: ['system-administrator'], mustChangePassword: false },
  /** Holds the system-administrator role and no company, and is only ever used to add companies of their own: what they have accumulates run after run. */
  creator: { username: 'e2e-creator', displayName: 'Cleo Creator', email: 'e2e-creator@example.test', roles: ['system-administrator'], mustChangePassword: false },
  /** No roles: sees only the personal Settings pages. */
  member: { username: 'e2e-member', displayName: 'Grace Member', email: 'e2e-member@example.test', roles: [], mustChangePassword: false },
  /** Another person, for the tests that sign two people in at once. */
  other: { username: 'e2e-other', displayName: 'Linus Other', email: 'e2e-other@example.test', roles: [], mustChangePassword: false },
  /** Has to choose a new password before anything else. Recreated by every test that changes it. */
  forced: { username: 'e2e-forced', displayName: 'Frank Forced', email: 'e2e-forced@example.test', roles: [], mustChangePassword: true },
} as const satisfies Record<string, TestUser>;

export type UserKey = keyof typeof USERS;

/** The password every test user has at the start of a run. Chosen by the setup; the name of the variable is the only thing in the repository. */
export function testPassword(): string {
  const password = process.env['E2E_PASSWORD'];
  if (!password) {
    throw new Error('E2E_PASSWORD is not set: the tests must be started through Playwright, which runs e2e/global-setup.ts first.');
  }
  return password;
}
