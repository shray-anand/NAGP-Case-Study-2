// The client init hook: registers the component library before the app renders (research R13).
import type { ClientInit } from '@sveltejs/kit/hooks';
import { defineCustomElements } from '@teampulse/ui-components';

export const init: ClientInit = () => {
  defineCustomElements();
};
