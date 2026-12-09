import { Component, computed, input, linkedSignal } from '@angular/core';
import { InitialsPipe } from './initials';

export type AvatarSize = 'sm' | 'md' | 'lg';

/** `brand` is the default look, in the brand tint; `neutral` is a plain raised disc, for where the brand colour is already doing something. */
export type AvatarTone = 'brand' | 'neutral';

/**
 * A round chip that stands for a person: their picture, or the initials of their name when there is none or it will not load.
 *
 * The name is always written next to an avatar (a user's name in the account menu, a row's name in a list), so by default the avatar
 * is decoration and is hidden from assistive technology. Where it stands alone, give it a `label`, which makes it an image with that name.
 *
 * It is a raised disc (docs/adr/0014: a thing you can press, like the account menu button it usually sits in); the sizes are the
 * `--erp-avatar-size-*` tokens.
 */
@Component({
  selector: 'erp-avatar',
  imports: [InitialsPipe],
  templateUrl: './avatar.html',
  styleUrl: './avatar.scss',
  host: {
    '[attr.data-size]': 'size()',
    '[attr.data-tone]': 'tone()',
    '[attr.role]': 'label() ? "img" : null',
    '[attr.aria-label]': 'label() || null',
    '[attr.aria-hidden]': 'label() ? null : "true"',
  },
})
export class Avatar {
  /** Whose it is; the initials come from it. Empty shows `?`. */
  readonly name = input.required<string | null | undefined>();
  /** The address of a picture. When it is missing, or cannot be loaded, the initials are shown. */
  readonly src = input<string | null | undefined>(undefined);
  readonly size = input<AvatarSize>('md');
  readonly tone = input<AvatarTone>('brand');
  /** The accessible name, for an avatar that is not next to the name it stands for. Without it the avatar is decoration. */
  readonly label = input<string | undefined>(undefined);

  // A new picture gets its own chance: what happened to the last one is forgotten.
  private readonly failed = linkedSignal<string | null | undefined, boolean>({ source: this.src, computation: () => false });
  protected readonly loaded = linkedSignal<string | null | undefined, boolean>({ source: this.src, computation: () => false });

  protected readonly showImage = computed(() => !!this.src() && !this.failed());
  /** The initials stay until the picture is there, and always show if it never arrives. A picture with transparent parts must not show them through. */
  protected readonly showInitials = computed(() => !(this.showImage() && this.loaded()));

  protected onLoaded(): void {
    this.loaded.set(true);
  }

  protected onFailed(): void {
    this.failed.set(true);
  }
}
