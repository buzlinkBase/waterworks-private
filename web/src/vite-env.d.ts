/// <reference types="vite/client" />

// The platform's variables (VITE_PREFIX_AUTH, VITE_PRODUCT_URL_*, ...) are declared by @onepunch/core.
interface ImportMetaEnv {
  /** Water Works' own API, e.g. http://localhost:5085. */
  readonly VITE_PREFIX_WATERWORKS?: string;
  readonly VITE_APP_NAME?: string;
}
