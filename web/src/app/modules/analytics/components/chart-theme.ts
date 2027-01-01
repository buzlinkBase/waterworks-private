import { theme } from "antd";
import { useThemeStore } from "@onepunch/core/stores/theme.store";
import { useBrandColor } from "@onepunch/core/theme/use-brand-palette";

/**
 * Colors of a chart with several series, always in this order. Neighbours stay apart for color-blind readers in both modes (checked with the
 * dataviz palette validator), which the company's brand color can't promise: it may sit too near one of them. Some are faint on white,
 * so every chart also has a Table view. A seventh series must become part of "Other".
 */
const SERIES = {
  light: ["#257de0", "#f47230", "#00b894", "#f2a600", "#ee7fac", "#008a17"],
  dark: ["#338ced", "#e76624", "#00a888", "#d28e05", "#e24d8b", "#0aac23"],
} as const;

export function useChartTheme(seriesCount: number) {
  const mode = useThemeStore((s) => s.mode);
  const { token } = theme.useToken();
  const brand = useBrandColor();
  return {
    // Alone on its chart, a series wears the brand color.
    series: seriesCount === 1 ? [brand] : SERIES[mode],
    surface: token.colorBgContainer, grid: token.colorBorderSecondary, text: token.colorTextSecondary, hover: token.colorFillSecondary,
  };
}
