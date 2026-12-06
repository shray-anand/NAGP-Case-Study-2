# Contracts: slice 10

This slice changes no HTTP API, event schema or route. Its contracts are the interfaces between the
component library, the app and contributors:

| File | What it fixes |
| --- | --- |
| [design-tokens.md](design-tokens.md) | Every token name, value and role, and the contrast pairs the test checks |
| [ui-components.md](ui-components.md) | The new components' properties, events and slots, and what stays fixed on the existing eight |
| [app-structure.md](app-structure.md) | Where each kind of code lives in the app and the library, and each page's state class |
| [frontend-conventions.md](frontend-conventions.md) | The rules copied into CLAUDE.md, each with how it is enforced |

`contracts/openapi/*`, `contracts/events/*` and `contracts/notifications/*` at the repository root
are unchanged.
