// Registers the library's scoped components before every page test, so pages render them for real
// and their slotted native controls are found by role (research R2). The eight shadow components
// stay unregistered: page tests read them as contracts, through their attributes, as before.
import { SCOPED_COMPONENTS } from './constants.ts';

for (const define of SCOPED_COMPONENTS) {
  define();
}
