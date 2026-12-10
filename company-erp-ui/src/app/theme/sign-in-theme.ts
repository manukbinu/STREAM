// The brand of the pages outside the application (sign in, choose a new password): the product's names and the files that show them. The colours, the
// frame, the sizes and the type are tokens in tokens/_sign-in.scss; this file holds only what a stylesheet cannot. Paths are files in `public/`.

/** A photograph as WebP, with a JPEG for a browser that cannot read it. */
export interface SignInPicture {
  readonly webp: string;
  readonly jpg: string;
}

export interface SignInBrand {
  readonly productName: string;
  readonly vendorName: string;
  /** The company's website (`https://…`), linked from the sign-in page: the company's name at the top and a link at the bottom. `null` shows no link. */
  readonly website: string | null;
  /** The colour of the sign-in panel's button when an organization chose none: the logo's navy, as `--erp-sign-in-navy` in the tokens. */
  readonly accent: string;
  /** The mark of the product, drawn on its own white tile. */
  readonly logo: string;
  /**
   * The photograph behind the product panel: `{ webp: 'brand/office.webp', jpg: 'brand/office.jpg' }`, at most 300 KB, with a licence that allows it.
   * Until there is one the panel is the navy gradient, which is also what shows while a photograph loads.
   */
  readonly picture: SignInPicture | null;
}

export const SIGN_IN_BRAND: SignInBrand = {
  productName: 'Quadfarm ERP',
  vendorName: 'QuadFarm Digital Solutions',
  website: 'https://quadfarmdigitalsolutions.com',
  accent: '#062757',
  logo: 'brand/quadfarm-icon.svg',
  picture: null,
};
