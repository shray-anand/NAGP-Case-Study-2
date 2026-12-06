// The `no-restricted-syntax` selectors behind conventions rules 3, 4, 5, 9 and 14
// (specs/009-ui-makeover-standards contracts/frontend-conventions.md, research R7).
import { TEXT_ATTRIBUTES, TIMER_AND_FETCH_CALLS } from './constants.js';

/** Rule 3: types, interfaces and enums only in `types.ts`. */
export const typeDeclarations = ['TSInterfaceDeclaration', 'TSTypeAliasDeclaration', 'TSEnumDeclaration'].map(
  (selector) => ({ selector, message: 'Declare types, interfaces and enums in a types.ts file (rule 3).' }),
);

/** Rule 4: named (SCREAMING_CASE) constants only in `constants.ts` or a messages file. */
export const namedConstants = [
  {
    selector: "VariableDeclaration[kind='const'] > VariableDeclarator > Identifier.id[name=/^[A-Z][A-Z0-9_]+$/]",
    message: 'Declare named constants in a constants.ts file (rule 4).',
  },
];

/** Rules 5, 9 and 14 in Svelte files: no literal text, no fetching or timers, runes only. */
export const svelteOnly = [
  {
    selector: 'SvelteText[value=/[A-Za-z]/]:not(SvelteStyleElement > SvelteText)',
    message: 'Take user-facing text from #lib/messages (rule 5).',
  },
  {
    selector: `SvelteAttribute[key.name=/^(${TEXT_ATTRIBUTES})$/] > SvelteLiteral[value=/[A-Za-z]/]`,
    message: 'Take user-facing attribute text from #lib/messages (rule 5).',
  },
  {
    selector: `CallExpression[callee.name=/^(${TIMER_AND_FETCH_CALLS})$/], CallExpression[callee.property.name=/^(${TIMER_AND_FETCH_CALLS})$/]`,
    message: 'Fetch, poll and watch in a lib module or a state class, not in a .svelte file (rule 9).',
  },
  {
    selector: "ExportNamedDeclaration > VariableDeclaration[kind='let']",
    message: 'Use $props(), not export let (rule 14).',
  },
  {
    selector: "LabeledStatement[label.name='$']",
    message: 'Use $derived or $effect, not $: (rule 14).',
  },
];

/** Rules 5 and 15 in Stencil components: no literal text in JSX or in a property default. */
export const jsxOnly = [
  {
    selector: 'JSXText[value=/[A-Za-z]/]',
    message: "Take user-facing text from a property with a default in the component's messages.ts (rule 5).",
  },
  {
    selector: `JSXAttribute[name.name=/^(${TEXT_ATTRIBUTES})$/] > Literal`,
    message: "Take user-facing attribute text from the component's messages.ts (rule 5).",
  },
  {
    selector: 'PropertyDefinition[decorators.length>0] > Literal.value[value=/[A-Z]|\\s/]',
    message: "Default a text property from the component's messages.ts (rule 15).",
  },
];
