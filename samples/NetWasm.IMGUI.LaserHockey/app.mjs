import { open } from "./browser/NetWasm.IMGUI.LaserHockey.mjs";

const app = await open();
const result = await app.start("#canvas");
console.log("NetWasm.IMGUI.LaserHockey init:", result);
window.addEventListener("pagehide", async () => {
  app.stop();
  await app.close();
});
