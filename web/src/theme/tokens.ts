import type { ThemeConfig } from 'antd';

const fontFamily =
  '"Segoe UI Variable Text", "Segoe UI", "Microsoft YaHei UI", "PingFang SC", "Microsoft YaHei", sans-serif';

/**
 * 全局 Ant Design 主题。页面不逐页覆盖样式，所有控件从这里继承皮肤。
 * 视觉世界「石英台」：冷中性底、实白面板、发丝线分界；权威说明见 docs/界面设计规范.md。
 */
export const themeConfig: ThemeConfig = {
  token: {
    colorPrimary: '#6d28d9',
    colorInfo: '#175cd3',
    colorSuccess: '#067647',
    colorWarning: '#b54708',
    colorError: '#b42318',
    colorSuccessBg: '#ecfdf3',
    colorSuccessBorder: '#abefc6',
    colorWarningBg: '#fffaeb',
    colorWarningBorder: '#fedf89',
    colorErrorBg: '#fef3f2',
    colorErrorBorder: '#fecdca',
    colorInfoBg: '#eff8ff',
    colorInfoBorder: '#b2ddff',
    colorTextBase: '#16181d',
    colorText: '#16181d',
    colorTextSecondary: '#4b5060',
    colorTextTertiary: '#5f6673',
    colorTextQuaternary: '#6a7080',
    // 占位符与描述文字显式抬到 AA（4.5:1 以上），不沿用默认的 25% 透明度
    colorTextPlaceholder: '#6a7080',
    colorTextDescription: '#5f6673',
    colorBorder: 'rgba(22, 24, 29, 0.14)',
    colorBorderSecondary: 'rgba(22, 24, 29, 0.08)',
    colorBgBase: '#ffffff',
    colorBgLayout: '#f6f7f9',
    colorBgContainer: '#ffffff',
    colorBgElevated: '#ffffff',
    colorFillAlter: '#f6f7f9',
    colorFillSecondary: '#eef0f3',
    colorFillTertiary: '#f3f4f6',
    colorLink: '#6d28d9',
    colorLinkHover: '#5b21b6',
    colorLinkActive: '#4c1d95',
    borderRadius: 6,
    borderRadiusLG: 10,
    borderRadiusSM: 4,
    controlHeight: 34,
    fontFamily,
    fontSize: 14,
    lineHeight: 1.6,
    boxShadow: '0 12px 32px rgba(22, 24, 29, 0.12), 0 2px 6px rgba(22, 24, 29, 0.06)',
    boxShadowSecondary: '0 4px 12px rgba(22, 24, 29, 0.07), 0 1px 3px rgba(22, 24, 29, 0.05)',
    motionEaseOut: 'cubic-bezier(0.16, 1, 0.3, 1)',
    motionEaseInOut: 'cubic-bezier(0.4, 0, 0.2, 1)',
    motionDurationMid: '0.15s',
    motionDurationSlow: '0.22s',
    wireframe: false,
  },
  components: {
    Button: {
      borderRadius: 6,
      controlHeight: 34,
      fontWeight: 500,
      defaultShadow: '0 1px 2px rgba(22, 24, 29, 0.05)',
      primaryShadow: '0 1px 2px rgba(109, 40, 217, 0.24)',
      dangerShadow: 'none',
    },
    Input: {
      borderRadius: 6,
      controlHeight: 34,
      activeShadow: '0 0 0 3px rgba(109, 40, 217, 0.16)',
      hoverBorderColor: '#c4b5fd',
      activeBorderColor: '#6d28d9',
    },
    InputNumber: {
      borderRadius: 6,
      controlHeight: 34,
      activeShadow: '0 0 0 3px rgba(109, 40, 217, 0.16)',
      hoverBorderColor: '#c4b5fd',
      activeBorderColor: '#6d28d9',
    },
    Select: {
      borderRadius: 6,
      controlHeight: 34,
      optionSelectedBg: '#f2edfe',
      optionActiveBg: '#f6f3fe',
    },
    Table: {
      headerBg: '#fafafb',
      headerColor: '#5f6673',
      headerSplitColor: 'transparent',
      rowHoverBg: '#f8f9fb',
      borderColor: 'rgba(22, 24, 29, 0.07)',
      headerBorderRadius: 0,
      cellPaddingBlock: 12,
      cellPaddingBlockMD: 12,
      cellPaddingInline: 16,
    },
    Tabs: {
      inkBarColor: '#6d28d9',
      itemSelectedColor: '#16181d',
      itemHoverColor: '#6d28d9',
      titleFontSize: 14,
    },
    Menu: {
      itemBorderRadius: 6,
      itemSelectedBg: '#efe9fd',
      itemSelectedColor: '#5b21b6',
      itemHoverBg: '#f6f3fe',
      itemHeight: 34,
      itemMarginInline: 8,
      itemPaddingInline: 12,
    },
    Card: {
      borderRadiusLG: 10,
      paddingLG: 20,
    },
    Modal: {
      borderRadiusLG: 14,
    },
    Tag: {
      borderRadiusSM: 4,
    },
    Form: {
      labelColor: '#4b5060',
      labelFontSize: 13,
      verticalLabelPadding: '0 0 6px',
    },
    Descriptions: {
      labelBg: '#fafafb',
    },
    Layout: {
      headerBg: 'transparent',
      siderBg: 'transparent',
      bodyBg: 'transparent',
    },
    Switch: {
      trackMinWidth: 38,
    },
    Pagination: {
      itemActiveBg: '#f2edfe',
      itemSize: 30,
    },
  },
};
