package serveragent

// validateUnitName 只接受 systemd 允许的单元名字符，避免把参数注入 dbus 或 CLI。
func validateUnitName(name string) error {
	if name == "" || len(name) > 255 {
		return &agentError{code: "invalid_request", message: "非法的服务名"}
	}

	for _, char := range name {
		switch {
		case char >= 'a' && char <= 'z':
		case char >= 'A' && char <= 'Z':
		case char >= '0' && char <= '9':
		case char == '.', char == '_', char == '-', char == '@', char == ':':
		default:
			return &agentError{code: "invalid_request", message: "服务名包含非法字符"}
		}
	}

	return nil
}
