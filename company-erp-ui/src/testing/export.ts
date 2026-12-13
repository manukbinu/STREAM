import { FILE_EXPORTER, type ExportParams, type FileExporter } from '@erp/ui';
import { expect, vi } from 'vitest';
import { buttonByName, textOf } from './dom';

/** A file exporter that makes nothing, and says what it was asked for: what a list or a window that prints and exports is given in its spec. */
export function exporterStub() {
  const download = vi.fn<FileExporter['download']>((_url, fallbackName) => Promise.resolve(fallbackName));
  const openInNewTab = vi.fn<FileExporter['openInNewTab']>(() => Promise.resolve('opened'));
  return { download, openInNewTab, provider: { provide: FILE_EXPORTER, useValue: { download, openInNewTab } } };
}

/** The entries of the menu that is open. */
export const menuEntries = (): string[] => [...document.querySelectorAll('.cdk-overlay-container [role="menuitem"]')].map((entry) => textOf(entry));

/** Opens the print and export menu named `menu` inside `root`, and waits until it is there. */
export async function openExportMenu(root: ParentNode, menu: string): Promise<void> {
  buttonByName(root, menu).click();
  await vi.waitFor(() => expect(document.querySelector('.cdk-overlay-container [role="menu"]')).not.toBeNull());
}

/** Chooses `entry` ("Print", "Download PDF", "Download Excel") of the menu named `menu` inside `root`. */
export async function chooseFromExportMenu(root: ParentNode, menu: string, entry: string): Promise<void> {
  await openExportMenu(root, menu);
  ([...document.querySelectorAll<HTMLButtonElement>('.cdk-overlay-container [role="menuitem"]')].find((candidate) => textOf(candidate) === entry) as HTMLButtonElement).click();
}

/** Whether the menu named `menu` is in `root`. */
export const hasExportMenu = (root: ParentNode, menu: string): boolean => [...root.querySelectorAll('button')].some((button) => button.getAttribute('aria-label') === menu);

export type { ExportParams };
