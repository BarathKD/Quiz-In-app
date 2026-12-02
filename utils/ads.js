/*
  ads.js - all ad rules in one place (placeholder until AdMob is added).
  Exports: refreshAdsFree, bannerAllowed, maybeShowInterstitial, showRewardedAd.
  Used by: components/AdBanner.js (banner), screens/QuizSummaryScreen.js (full-screen ad), screens/QuizScreen.js (revive ad).
  The admin controls everything from the web Settings page (gameSettings.ads*, see utils/storage.js).
  Real ads need react-native-google-mobile-ads and an EAS development build (not Expo Go).
  When real ads are added, only the three "SHOW" spots below change; the rules around them stay.
*/
import { gameSettings, getPacks } from "./api";

// adsFree: true when the player bought a pack and the admin says buyers see no ads. Filled by refreshAdsFree().
let adsFree = false;
// finishedQuizzes: counts finished quizzes in this app session, to know when the next full-screen ad is due.
let finishedQuizzes = 0;

// refreshAdsFree(): asks the server which packs the player owns. Call it after login and after a purchase.
// Offline or local mode: keeps the old value (never throws).
export const refreshAdsFree = async () => {
  try {
    const packs = await getPacks();
    adsFree = gameSettings.adsHideForBuyers && packs.some((p) => p.owned);
  } catch (error) {
    // keep the old value
  }
};

// adsAllowed(): master check used by every ad type. False when the admin turned ads off or the player is a buyer.
const adsAllowed = () => !!gameSettings.adsEnabled && !adsFree;

// bannerAllowed(): true when a banner may be shown now (used by components/AdBanner.js).
export const bannerAllowed = () => adsAllowed() && !!gameSettings.adsBannerEnabled;

// maybeShowInterstitial(): call once when a quiz is finished. Shows a full-screen ad after every
// gameSettings.adsInterstitialEvery finished quizzes. Returns true when an ad was shown.
export const maybeShowInterstitial = async () => {
  if (!adsAllowed() || !gameSettings.adsInterstitialEnabled) return false;
  finishedQuizzes += 1;
  if (finishedQuizzes % Math.max(1, gameSettings.adsInterstitialEvery) !== 0) return false;
  // SHOW: real full-screen (interstitial) ad goes here. Placeholder: only a log line.
  if (__DEV__) console.log("[ads] interstitial would show now");
  return true;
};

// showRewardedAd(): shows a rewarded ad. Returns a Promise<boolean>: true when the reward is earned.
// If the admin turned rewarded ads off (or ads are off / the player is a buyer), the reward is given without an ad.
export const showRewardedAd = async () => {
  if (!adsAllowed() || !gameSettings.adsRewardedEnabled) return true;
  // SHOW: real rewarded ad goes here. Placeholder: always rewards.
  return true;
};
