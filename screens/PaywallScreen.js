/*
  PaywallScreen - shows a paid pack and lets the user buy it.
  ROUTE PARAMS: { pack, user } where pack comes from getPacks() (utils/api.js).
  FLOW: Buy button -> buyPack() (utils/billing.js) -> server unlocks the pack -> go back (Levels reloads on focus).
  TALKS TO: utils/billing.js, utils/i18n.js (t), utils/theme.js (colors).
*/
import React, { useState } from "react";
import { View, Text, StyleSheet, Alert, ActivityIndicator } from "react-native";
import { Ionicons } from "@expo/vector-icons";
import Header from "../components/header";
import PressableScale from "../components/PressableScale";
import { buyPack } from "../utils/billing";
import { refreshAdsFree } from "../utils/ads";
import { useLang } from "../utils/i18n";
import { colors, shadow } from "../utils/theme";

export default function PaywallScreen({ navigation, route }) {
  const { pack, user } = route.params;
  const { t } = useLang();
  // State: busy = purchase in progress (disables the button).
  const [busy, setBusy] = useState(false);

  // Handler: Buy button. Shows a message for each result, goes back after success.
  const handleBuy = async () => {
    if (busy) return;
    setBusy(true);
    const result = await buyPack(pack, user?.id);
    setBusy(false);
    if (result.ok) {
      refreshAdsFree(); // buyers may see no ads (admin setting)
      Alert.alert(t("success"), t("packUnlocked"), [{ text: "OK", onPress: () => navigation.goBack() }]);
    } else if (result.reason === "not_available") {
      Alert.alert(t("error"), t("packBuyNotReady"));
    } else {
      Alert.alert(t("error"), t("packBuyFailed"));
    }
  };

  return (
    <View style={styles.container}>
      <Header title={t("packTitle")} onBack={() => navigation.goBack()} />
      <View style={styles.body}>
        <View style={styles.card}>
          <Ionicons name="lock-open-outline" size={44} color={colors.primary} />
          <Text style={styles.name}>{pack.name}</Text>
          <Text style={styles.line}>{t("packQuestions", { n: pack.totalQuestions })}</Text>
          <Text style={styles.line}>{t("packFreePreview", { n: pack.freeLevels })}</Text>
          {pack.priceText ? <Text style={styles.price}>{pack.priceText}</Text> : null}
        </View>
        <PressableScale style={[styles.buy, busy && { opacity: 0.6 }]} onPress={handleBuy}>
          {busy ? <ActivityIndicator color="#FFFFFF" /> : <Text style={styles.buyText}>{t("packBuy")}</Text>}
        </PressableScale>
      </View>
    </View>
  );
}

// Styles: colors from utils/theme.js (brand teal; no red / yellow).
const styles = StyleSheet.create({
  container: { flex: 1, backgroundColor: colors.bg },
  body: { flex: 1, padding: 20, justifyContent: "center" },
  card: { backgroundColor: colors.surface, borderRadius: 20, padding: 24, alignItems: "center", ...shadow },
  name: { fontSize: 22, fontWeight: "700", color: colors.ink, marginTop: 12, textAlign: "center" },
  line: { fontSize: 15, color: colors.muted, marginTop: 8, textAlign: "center" },
  price: { fontSize: 26, fontWeight: "700", color: colors.primary, marginTop: 16 },
  buy: { backgroundColor: colors.primary, borderRadius: 16, paddingVertical: 16, alignItems: "center", marginTop: 20 },
  buyText: { color: "#FFFFFF", fontSize: 17, fontWeight: "700" },
});
