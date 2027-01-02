import { defineConfig } from "cypress";
import "./scripts/harness-guard.mjs";

export default defineConfig({
  e2e: {
    baseUrl: "http://localhost:3000",
    supportFile: false,
    setupNodeEvents() {},
  },
});
