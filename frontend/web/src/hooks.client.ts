import type { ClientInit } from '@sveltejs/kit/hooks';
import { defineCustomElements } from '@teampulse/ui-components';

// Registers every component in the library, once, before the app renders (research R13).
export const init: ClientInit = () => {
  defineCustomElements();
};
