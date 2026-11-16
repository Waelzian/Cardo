import type { ThemeConfig } from 'antd';

const fontFamily =
  '"Segoe UI Variable Text", "Segoe UI", "Microsoft YaHei UI", "PingFang SC", "Microsoft YaHei", sans-serif';

/**
 * 全局 Ant Design 主题。页面不逐页覆盖样式，所有控件从这里继承皮肤。
 * 设计依据见 docs/界面设计规范.md（Fluent 流体玻璃）。
 */
export const themeConfig: ThemeConfig = {
  token: {
    colorPrimary: '#8b3bd1',
    colorInfo: '#0f6cbd',
    colorSuccess: '#107c41',
    colorWarning: '#9d5d00',
    colorError: '#c42b1c',
    colorSuccessBg: '#e8f5ee',
    colorSuccessBorder: '#b7dfc9',
    colorWarningBg: '#fdf3e5',
    colorWarningBorder: '#ecd3ae',
    colorErrorBg: '#fdecea',
    colorErrorBorder: '#f0c2bd',
    colorInfoBg: '#eaf3fb',
    colorInfoBorder: '#bcd8f0',
    colorTextBase: '#1b1723',
    colorText: '#1b1723',
    colorTextSecondary: '#55505e',
    colorTextTertiary: '#6b6478',
    colorTextQuaternary: '#8c8697',
    colorBorder: 'rgba(27, 23, 35, 0.12)',
    colorBorderSecondary: 'rgba(27, 23, 35, 0.08)',
    colorBgBase: '#ffffff',
    colorBgLayout: '#f6f4fa',
    colorBgContainer: 'rgba(255, 255, 255, 0.92)',
    colorBgElevated: 'rgba(255, 255, 255, 0.96)',
    colorFillAlter: 'rgba(247, 241, 254, 0.7)',
    colorFillSecondary: 'rgba(240, 228, 253, 0.7)',
    colorLink: '#8b3bd1',
    colorLinkHover: '#7e33c4',
    colorLinkActive: '#6e2aae',
    borderRadius: 8,
    borderRadiusLG: 12,
    borderRadiusSM: 4,
    controlHeight: 36,
    fontFamily,
    fontSize: 14,
    lineHeight: 1.6,
    boxShadow: '0 12px 32px rgba(64, 34, 110, 0.14)',
    boxShadowSecondary: '0 4px 12px rgba(27, 23, 35, 0.08), 0 8px 24px rgba(64, 34, 110, 0.08)',
    motionEaseOut: 'cubic-bezier(0.1, 0.9, 0.2, 1)',
    motionEaseInOut: 'cubic-bezier(0.33, 0, 0.67, 1)',
    motionDurationMid: '0.15s',
    motionDurationSlow: '0.25s',
    wireframe: false,
  },
  components: {
    Button: {
      borderRadius: 8,
      controlHeight: 36,
      fontWeight: 500,
      defaultShadow: '0 1px 2px rgba(27, 23, 35, 0.06)',
      primaryShadow: '0 2px 6px rgba(139, 59, 209, 0.24)',
      dangerShadow: 'none',
    },
    Input: {
      borderRadius: 8,
      controlHeight: 36,
      activeShadow: '0 0 0 3px rgba(164, 88, 235, 0.22)',
      hoverBorderColor: '#b79ae0',
      activeBorderColor: '#8b3bd1',
    },
    InputNumber: {
      borderRadius: 8,
      controlHeight: 36,
      activeShadow: '0 0 0 3px rgba(164, 88, 235, 0.22)',
      hoverBorderColor: '#b79ae0',
      activeBorderColor: '#8b3bd1',
    },
    Select: {
      borderRadius: 8,
      controlHeight: 36,
      optionSelectedBg: '#f0e4fd',
      optionActiveBg: '#f7f1fe',
    },
    Table: {
      headerBg: 'transparent',
      headerColor: '#6b6478',
      headerSplitColor: 'transparent',
      rowHoverBg: '#f7f1fe',
      borderColor: 'rgba(27, 23, 35, 0.08)',
      headerBorderRadius: 0,
      cellPaddingBlock: 10,
      cellPaddingBlockMD: 10,
      cellPaddingInline: 16,
    },
    Tabs: {
      inkBarColor: '#8b3bd1',
      itemSelectedColor: '#1b1723',
      itemHoverColor: '#8b3bd1',
      titleFontSize: 14,
    },
    Menu: {
      itemBorderRadius: 8,
      itemSelectedBg: '#f0e4fd',
      itemSelectedColor: '#7e33c4',
      itemHoverBg: '#f7f1fe',
      itemHeight: 36,
      itemMarginInline: 8,
      itemPaddingInline: 12,
    },
    Card: {
      borderRadiusLG: 12,
      paddingLG: 24,
    },
    Modal: {
      borderRadiusLG: 16,
    },
    Tag: {
      borderRadiusSM: 4,
    },
    Form: {
      labelColor: '#55505e',
      labelFontSize: 13,
      verticalLabelPadding: '0 0 7px',
    },
    Descriptions: {
      labelBg: 'rgba(247, 241, 254, 0.6)',
    },
    Layout: {
      headerBg: 'transparent',
      siderBg: 'transparent',
      bodyBg: 'transparent',
    },
    Switch: {
      trackMinWidth: 40,
    },
  },
};
