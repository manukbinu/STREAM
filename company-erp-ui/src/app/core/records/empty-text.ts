import { inject } from '@angular/core';
import { PERMISSION_CHECKER } from '@erp/ui';

/**
 * The sentence under "No records yet": what to do about it, said only to a person who may do it. Somebody who may not add records is not
 * told to add one; they are told what it means that there are none to show (the checker reads signals, so the sentence follows the permissions).
 */
export function injectEmptyText(createPermission: string): (instruction: string, otherwise?: string) => string {
  const checker = inject(PERMISSION_CHECKER);
  return (instruction, otherwise = 'There is nothing to show here.') => (checker.can(createPermission) ? instruction : otherwise);
}
