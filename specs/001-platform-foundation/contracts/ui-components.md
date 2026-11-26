# Contract: UI Component Library (`@teampulse/ui-components`)

This is the public surface that the SvelteKit app, and any later consumer, depends on.

## Package exports

| Export | Content |
|---|---|
| `@teampulse/ui-components/tokens.css` | The design tokens: CSS custom properties on `:root` (data model section 8). Imported once by the app's root layout |
| `@teampulse/ui-components` | `defineCustomElements()`, which registers every component in the library. It is built with Stencil's `dist-custom-elements` output and the `bundle` export behaviour. The app calls it once, in its client `init` hook |
| `@teampulse/ui-components/components/<tag>.js` | One component per file, for consumers that register selectively |
| Type declarations | Typings for each element's properties in TypeScript and in Svelte templates |

## `<tp-progress-ring>`

| Property (attribute) | Type | Default | Rule |
|---|---|---|---|
| `value` (`value`) | number | `0` | Clamped to 0–100. Values outside the range are clamped; `NaN` counts as 0 |
| `label` (`label`) | string | **required** | The accessible name, for example "Weekly goal" |
| `size` (`size`) | `sm` \| `md` \| `lg` | `md` | Visual size only. Diameter and stroke come from the `--tp-size-ring-*` tokens |

**Accessibility:**
- **Role:** the host element has `role="progressbar"`, with `aria-valuemin="0"`,
  `aria-valuemax="100"`, `aria-valuenow` set to the clamped and rounded value, and `aria-label`
  set to `label`.
- **Text:** the percentage is also rendered as visible text inside the ring.
- **Decoration:** the ring's SVG is hidden from assistive technology with `aria-hidden="true"`.

**Styling:**
- **Tokens only:** the component uses tokens only. It has no literal colours, sizes or radii.
- **Theming:** consumers theme it by overriding tokens. The component has no other style
  inputs.

**Events:** none.

## Preview

Running `npm run start -w @teampulse/ui-components` opens a local preview page at
`http://localhost:3333`. The page shows each component with sample inputs. For
`tp-progress-ring` that is the values 0, 35, 100 and an out-of-range value, in all three sizes.
