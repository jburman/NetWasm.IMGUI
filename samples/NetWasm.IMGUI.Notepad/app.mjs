import { open } from "./browser/NetWasm.IMGUI.Notepad.mjs";

const app = await open();
const result = await app.start("#canvas");
console.log("NetWasm.IMGUI.Notepad init:", result);
window.addEventListener("pagehide", async () => {
  app.stop();
  await app.close();
});
