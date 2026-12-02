/*
  AdBanner - a banner ad slot at the bottom of a screen.
  Shows nothing when ads are off (admin Settings > Ads) or the player is a buyer (utils/ads.js bannerAllowed).
  Placeholder: only while developing (__DEV__) it draws a small grey box so you can see where the banner will sit.
  When AdMob is added, put the real BannerAd inside the SHOW spot.
*/
import React from "react";
import { View, Text, StyleSheet } from "react-native";
import { bannerAllowed } from "../utils/ads";
import { colors } from "../utils/theme";

export default function AdBanner() {
  if (!bannerAllowed()) return null;
  // SHOW: real banner ad goes here. Release builds draw nothing until then.
  if (!__DEV__) return null;
  return (
    <View style={styles.box}>
      <Text style={styles.text}>Ad banner (placeholder)</Text>
    </View>
  );
}

// Styles: small neutral box, theme colors only.
const styles = StyleSheet.create({
  box: { height: 50, backgroundColor: colors.tint, alignItems: "center", justifyContent: "center", borderTopWidth: 1, borderTopColor: colors.border },
  text: { fontSize: 12, color: colors.muted },
});
