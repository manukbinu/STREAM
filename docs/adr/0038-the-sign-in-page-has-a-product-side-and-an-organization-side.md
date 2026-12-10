# 0038. The sign-in page has a product side that never changes and a sign-in side the organization makes its own

Status: Accepted (2026-12-10). Builds on [0013](0013-design-tokens-and-the-theme-engine.md) and [0014](0014-neumorphic-glass-visual-identity.md); supersedes the upload limits of [0034](0034-personalization-as-built.md) and the default colour theme of [0024](0024-the-menu-preferences-and-appearance.md).

## Context

The sign-in page was one card in the middle of a page that an organization could colour or put a picture behind. The product owner (QuadFarm Digital Solutions) asked for a split page that shows what the product does, in the logo's navy and teal, with only the sign-in part open to customizing, pictures of up to 5 MB that fit their place, and light as the default theme.

## Decision

- **Two sides in a frame.** On a desktop the product side has two thirds of the width and the sign-in side one third; on a tablet the product side is a narrow column with the logo and headline; on a phone it is a band with the logo, and the form has the screen. The page never scrolls on a desktop or tablet: a form that needs more room scrolls inside its side. The change-password page is drawn on the same page.
- **The product side is fixed.** Its words, slides, logo and countries are in the code (`features/auth/sign-in-copy.ts`), its names and files in `theme/sign-in-theme.ts`, its colours and sizes in `theme/tokens/_sign-in.scss`. Nothing in Settings reaches it. Until a licensed photograph is added to the theme file, it is the navy gradient.
- **The sign-in side is the organization's.** Settings, Login page (headline, message, logo, background picture or colour, accent) applies there and nowhere else. An accent replaces the page's own navy through the theme engine, as before. Over a picture or a colour the form is on a see-through glass card (solid on a phone, where the text would otherwise not read, and where a person or their system asks for no transparency). It names no company: an installation can have several.
- **The brand is a region of the theme.** Inside the page the primary colour is navy on light and bright teal (with navy text) on dark, whatever the application's brand colour is. The contrast of every pair, the panel's text over its overlay with a white picture behind it included, is checked by `tools/theme-tokens.test.mjs`. White is never put on the teals.
- **The slides are a library component** (`erp-carousel`): they turn every six seconds, wait under the pointer and the keyboard, can be stopped for good, turn nothing for a person who asked for less motion, and are read out only while nothing turns by itself.
- **Pictures: up to 5 MiB** for the logo (2048 pixels a side) and the background (4096), with 6 MiB for the whole upload request at the gateway and the service. As before nothing is re-encoded or resized: the page fits the picture to its place (the logo whole, the background covering its side), the Settings screen says what a picture weighs, and a phone fetches neither.
- **Light is the default theme**, in the engine, the first-paint script and the server's settings registry. The device's setting counts only for a person who chose "Match my device".
- **A forgotten password** is reset by an administrator (reset by email is deferred), and the page says so.

## Consequences

The sign-in page advertises the product, so its words change with a release, not in Settings. An organization has less room for its picture than before (one side instead of the whole page), and a picture chosen for the old page may want replacing. A 5 MB background is 5 MB for every first-time visitor on a desktop (it is cached for a day). People who never chose a theme, on a device set to dark, now see light. A second language needs the words moved into a translation file; the layout already mirrors for a right-to-left one.
