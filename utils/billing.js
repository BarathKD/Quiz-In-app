/*
  billing.js - buying a paid pack.
  Exports: buyPack(pack, userId).
  Used by: screens/PaywallScreen.js.
  Two modes (see BILLING_TEST in utils/config.js):
    - Test mode (development): makes a fake token "TEST-..." and sends it to the server (POST /api/purchases).
      The server accepts it only when it runs in Test billing mode (Development, or Billing:Mode = Test).
    - Real mode: Google Play Billing is NOT added yet. It needs an EAS development build and a Play Console product
      with the same product id as the pack. This is the one place to add it later: start the Play purchase for
      pack.productId, then send the real purchase token to purchasePack().
  Returns { ok: true } or { ok: false, reason } where reason is "not_available", "cancelled" or "failed".
*/
import { BILLING_TEST } from "./config";
import { purchasePack } from "./api";

// buyPack: runs the purchase for one pack and unlocks it on the server.
export const buyPack = async (pack, userId) => {
  if (!BILLING_TEST) {
    // Real Google Play Billing is not connected yet
    return { ok: false, reason: "not_available" };
  }
  try {
    // Fake token, different for every try, so the server sees it as a new payment
    const token = `TEST-${userId || "user"}-${pack.id}-${Date.now()}`;
    await purchasePack(pack.productId, token);
    return { ok: true };
  } catch (error) {
    console.warn("Purchase failed:", error);
    return { ok: false, reason: "failed" };
  }
};
