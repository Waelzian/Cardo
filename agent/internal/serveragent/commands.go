package serveragent

const (
	actionServiceStart   = "service.start"
	actionServiceStop    = "service.stop"
	actionServiceRestart = "service.restart"

	actionContainerStart   = "container.start"
	actionContainerStop    = "container.stop"
	actionContainerRestart = "container.restart"

	actionSyncInventory = "host.sync_inventory"
)

// parseAction 把白名单动作拆成服务/容器操作名；不合法动作直接拒绝。
func parseAction(value string) (action, operation string, ok bool) {
	switch value {
	case actionServiceStart:
		return value, "start", true
	case actionServiceStop:
		return value, "stop", true
	case actionServiceRestart:
		return value, "restart", true
	case actionContainerStart:
		return value, "start", true
	case actionContainerStop:
		return value, "stop", true
	case actionContainerRestart:
		return value, "restart", true
	case actionSyncInventory:
		return value, "", true
	default:
		return value, "", false
	}
}
