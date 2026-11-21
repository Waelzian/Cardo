export type Lang = "zh" | "en";

export type MessageKey =
  | "brand.tagline"
  | "nav.primary"
  | "nav.overview"
  | "nav.identity"
  | "nav.platform"
  | "nav.collapse"
  | "nav.expand"
  | "nav.users"
  | "nav.groups"
  | "nav.roles"
  | "nav.clients"
  | "nav.resources"
  | "nav.scopes"
  | "nav.keys"
  | "nav.settings"
  | "nav.footer"
  | "top.search"
  | "top.demo"
  | "top.account"
  | "top.language"
  | "users.title"
  | "users.subtitle"
  | "users.invite"
  | "users.export"
  | "users.searchPlaceholder"
  | "users.statusAll"
  | "users.groupAll"
  | "users.roleAll"
  | "users.count"
  | "users.results"
  | "users.tabs.all"
  | "users.summary.users"
  | "users.summary.active"
  | "users.summary.pending"
  | "users.summary.mfa"
  | "users.table.number"
  | "users.table.user"
  | "users.table.status"
  | "users.table.roles"
  | "users.table.groups"
  | "users.table.mfa"
  | "users.table.lastSeen"
  | "users.pager"
  | "users.pagerLabel"
  | "status.active"
  | "status.pending"
  | "status.disabled"
  | "leaf.record"
  | "leaf.role"
  | "leaf.group"
  | "leaf.mfa"
  | "leaf.lastSeen"
  | "leaf.seeAlso"
  | "leaf.sessions"
  | "leaf.clients"
  | "leaf.assignments"
  | "leaf.groups"
  | "leaf.open"
  | "empty.title"
  | "empty.body"
  | "notFound.title"
  | "notFound.body"
  | "overview.title"
  | "overview.subtitle"
  | "overview.users"
  | "overview.groups"
  | "overview.clients"
  | "overview.resources";

export const messages: Record<Lang, Record<MessageKey, string>> = {
  zh: {
    "brand.tagline": "身份 · 流量 · 服务器",
    "nav.primary": "主导航",
    "nav.overview": "总览",
    "nav.identity": "身份",
    "nav.platform": "平台",
    "nav.collapse": "收起导航",
    "nav.expand": "展开导航",
    "nav.users": "用户",
    "nav.groups": "用户组",
    "nav.roles": "角色",
    "nav.clients": "客户端",
    "nav.resources": "资源",
    "nav.scopes": "Scope",
    "nav.keys": "签名密钥",
    "nav.settings": "设置",
    "nav.footer": "内部部署 · Cardo 0.1",
    "top.search": "搜索用户、邮箱或 ID",
    "top.demo": "演示",
    "top.account": "账号",
    "top.language": "语言",
    "users.title": "用户",
    "users.subtitle": "组织的身份目录、访问状态与最近活动。",
    "users.invite": "邀请用户",
    "users.export": "导出",
    "users.searchPlaceholder": "按姓名、邮箱或 ID 搜索",
    "users.statusAll": "状态：全部",
    "users.groupAll": "用户组：全部",
    "users.roleAll": "角色：全部",
    "users.count": "184 条记录 · 6 待激活",
    "users.results": "条结果",
    "users.tabs.all": "全部",
    "users.summary.users": "用户",
    "users.summary.active": "启用",
    "users.summary.pending": "待激活",
    "users.summary.mfa": "已启用 MFA",
    "users.table.number": "编号",
    "users.table.user": "用户",
    "users.table.status": "状态",
    "users.table.roles": "角色",
    "users.table.groups": "用户组",
    "users.table.mfa": "MFA",
    "users.table.lastSeen": "最近登录",
    "users.pager": "1–12 / 184",
    "users.pagerLabel": "第 1 页，共 1 页",
    "status.active": "启用",
    "status.pending": "待激活",
    "status.disabled": "已停用",
    "leaf.record": "档案",
    "leaf.role": "角色",
    "leaf.group": "用户组",
    "leaf.mfa": "MFA",
    "leaf.lastSeen": "最近登录",
    "leaf.seeAlso": "交叉引用",
    "leaf.sessions": "活动会话",
    "leaf.clients": "已授权客户端",
    "leaf.assignments": "角色分配",
    "leaf.groups": "用户组",
    "leaf.open": "查看完整档案",
    "empty.title": "没有匹配的记录",
    "empty.body": "调整筛选条件，或清除搜索后重试。",
    "notFound.title": "页面不存在",
    "notFound.body": "该地址没有对应的页面。",
    "overview.title": "总览",
    "overview.subtitle": "身份、流量与服务器的当前状态。",
    "overview.users": "用户",
    "overview.groups": "用户组",
    "overview.clients": "客户端",
    "overview.resources": "资源",
  },
  en: {
    "brand.tagline": "Identity · Traffic · Servers",
    "nav.primary": "Primary",
    "nav.overview": "Overview",
    "nav.identity": "Identity",
    "nav.platform": "Platform",
    "nav.collapse": "Collapse navigation",
    "nav.expand": "Expand navigation",
    "nav.users": "Users",
    "nav.groups": "Groups",
    "nav.roles": "Roles",
    "nav.clients": "Clients",
    "nav.resources": "Resources",
    "nav.scopes": "Scopes",
    "nav.keys": "Signing keys",
    "nav.settings": "Settings",
    "nav.footer": "Internal deployment · Cardo 0.1",
    "top.search": "Search users, email or ID",
    "top.demo": "Demo",
    "top.account": "Account",
    "top.language": "Language",
    "users.title": "Users",
    "users.subtitle": "The organization's identity directory, access state, and recent activity.",
    "users.invite": "Invite user",
    "users.export": "Export",
    "users.searchPlaceholder": "Search by name, email or ID",
    "users.statusAll": "Status: all",
    "users.groupAll": "Group: all",
    "users.roleAll": "Role: all",
    "users.count": "184 records · 6 pending",
    "users.results": "results",
    "users.tabs.all": "All",
    "users.summary.users": "Users",
    "users.summary.active": "Active",
    "users.summary.pending": "Pending",
    "users.summary.mfa": "MFA enrolled",
    "users.table.number": "No.",
    "users.table.user": "User",
    "users.table.status": "Status",
    "users.table.roles": "Roles",
    "users.table.groups": "Groups",
    "users.table.mfa": "MFA",
    "users.table.lastSeen": "Last sign-in",
    "users.pager": "1–12 / 184",
    "users.pagerLabel": "Page 1 of 1",
    "status.active": "Active",
    "status.pending": "Pending",
    "status.disabled": "Disabled",
    "leaf.record": "Record",
    "leaf.role": "Role",
    "leaf.group": "Group",
    "leaf.mfa": "MFA",
    "leaf.lastSeen": "Last sign-in",
    "leaf.seeAlso": "See also",
    "leaf.sessions": "Active sessions",
    "leaf.clients": "Authorized clients",
    "leaf.assignments": "Role assignments",
    "leaf.groups": "Groups",
    "leaf.open": "Open full record",
    "empty.title": "No matching records",
    "empty.body": "Adjust the filters, or clear the search and try again.",
    "notFound.title": "Page not found",
    "notFound.body": "There is no page at this address.",
    "overview.title": "Overview",
    "overview.subtitle": "The current state of identity, traffic, and servers.",
    "overview.users": "Users",
    "overview.groups": "Groups",
    "overview.clients": "Clients",
    "overview.resources": "Resources",
  },
};
