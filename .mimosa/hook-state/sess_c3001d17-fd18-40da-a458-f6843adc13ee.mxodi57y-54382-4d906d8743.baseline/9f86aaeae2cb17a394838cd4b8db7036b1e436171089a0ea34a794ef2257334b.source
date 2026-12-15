package containercli

import (
	goruntime "runtime"
)

func hostOS() string   { return goruntime.GOOS }
func hostArch() string { return goruntime.GOARCH }

// Kind 返回规范化的运行时 kind（container.podman / container.docker）。
func (e *Executor) Kind() string { return e.kind }
