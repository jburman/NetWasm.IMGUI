import { open } from "./browser/NetWasm.IMGUI.SpaceInvaders.mjs";

const app = await open();
const result = await app.start("#canvas");
console.log("NetWasm.IMGUI.SpaceInvaders init:", result);
window.addEventListener("pagehide", async () => {
  app.stop();
  await app.close();
});
