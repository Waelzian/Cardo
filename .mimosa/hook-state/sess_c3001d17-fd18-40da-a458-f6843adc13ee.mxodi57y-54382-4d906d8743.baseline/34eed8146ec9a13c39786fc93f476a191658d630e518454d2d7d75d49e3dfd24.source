//go:build !windows

package serveragent

import agentv1 "cardo-agent/internal/proto/agentv1"

func validatePlatformPath(string) error { return nil }

func normalizePlatformPath(path string) string { return path }

func isVirtualRootPlatform(string) bool { return false }

func virtualRootEntries() []*agentv1.FileEntry { return nil }
