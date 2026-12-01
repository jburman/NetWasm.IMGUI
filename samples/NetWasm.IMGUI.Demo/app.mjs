import { open } from "./browser/NetWasm.IMGUI.Demo.mjs";

const app = await open();
const result = await app.start("#canvas");
console.log("NetWasm.IMGUI.Demo init:", result);
window.addEventListener("pagehide", async () => {
  app.stop();
  await app.close();
});
