import { open } from "./browser/NetWasm.IMGUI.DoomSharp.mjs";

const app = await open();
const result = await app.start("#canvas");
console.log("NetWasm.IMGUI.DoomSharp init:", result);
window.addEventListener("pagehide", async () => {
  app.stop();
  await app.close();
});
