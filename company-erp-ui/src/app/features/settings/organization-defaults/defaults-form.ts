import { PREFERENCE_KEYS, type FieldErrors, type PreferenceKey, type PreferenceValues } from '@erp/core';
import { SETTINGS } from '../appearance-settings';
import type { OrganizationDefaults, PolicyEntry } from '../settings-models';

/** What the organization's screen holds for each setting: the default (`null` for none) and whether it is locked. */
export interface DefaultsForm {
  readonly values: Readonly<Partial<Record<PreferenceKey, string | null>>>;
  readonly locked: ReadonlySet<PreferenceKey>;
}

export const EMPTY_FORM: DefaultsForm = { values: {}, locked: new Set() };

/** The screen's form for what the organization says. */
export function formOf(policy: OrganizationDefaults): DefaultsForm {
  const values: Partial<Record<PreferenceKey, string | null>> = {};
  const locked = new Set<PreferenceKey>();
  for (const key of PREFERENCE_KEYS) {
    const entry = policy[key];
    if (entry !== undefined) {
      values[key] = entry.value;
      if (entry.locked) {
        locked.add(key);
      }
    }
  }
  return { values, locked };
}

/**
 * What the form says, as the policy the server keeps (it replaces everything): a setting is in it only if it has a default or is locked, and a lock on
 * a setting that cannot be locked (the text size and the effects level, which are the person's always) is never sent: the server would refuse the whole save.
 */
export function policyOf(form: DefaultsForm): OrganizationDefaults {
  const policy: Partial<Record<PreferenceKey, PolicyEntry>> = {};
  for (const setting of SETTINGS) {
    const value = form.values[setting.key] ?? null;
    const locked = setting.lockable && form.locked.has(setting.key);
    if (value !== null || locked) {
      policy[setting.key] = { value, locked };
    }
  }
  return policy;
}

/** Whether two policies say the same: the same settings, with the same defaults and the same locks. */
export function samePolicy(a: OrganizationDefaults, b: OrganizationDefaults): boolean {
  return PREFERENCE_KEYS.every((key) => {
    const left = a[key];
    const right = b[key];
    return left === undefined || right === undefined ? left === right : left.value === right.value && left.locked === right.locked;
  });
}

/** The defaults the form holds as the values a person's preferences would hold, which is how the engine reads them. */
export function defaultsOf(form: DefaultsForm): PreferenceValues {
  const values: Partial<Record<PreferenceKey, string>> = {};
  for (const key of PREFERENCE_KEYS) {
    const value = form.values[key];
    if (value !== null && value !== undefined) {
      values[key] = value;
    }
  }
  return values;
}

/** What the server said about each setting (`settings.layout.radius`), and what it said that is not about one. */
export interface PlacedErrors {
  readonly byKey: Readonly<Partial<Record<PreferenceKey, readonly string[]>>>;
  readonly unplaced: readonly string[];
}

/** Puts the server's field errors on the settings they are about: the field is `settings.<key>`, whatever the case. */
export function placeErrors(fieldErrors: FieldErrors): PlacedErrors {
  const byKey: Partial<Record<PreferenceKey, readonly string[]>> = {};
  const unplaced: string[] = [];
  for (const [field, messages] of Object.entries(fieldErrors)) {
    const name = field.replace(/^settings\./i, '').toLowerCase();
    const key = PREFERENCE_KEYS.find((candidate) => candidate.toLowerCase() === name);
    if (key === undefined) {
      unplaced.push(...messages);
    } else {
      byKey[key] = [...(byKey[key] ?? []), ...messages];
    }
  }
  return { byKey, unplaced };
}
