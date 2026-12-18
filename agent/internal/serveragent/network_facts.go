package serveragent

import (
	"net"
	"net/netip"
	"sort"
	"strings"
)

type networkInterfaceFact struct {
	Name   string `json:"name"`
	IP     string `json:"ip"`
	Scope  string `json:"scope"`
	Family string `json:"family"`
}

var cgnatPrefix = netip.MustParsePrefix("100.64.0.0/10")

func collectNetworkFacts() map[string]any {
	interfaces, err := net.Interfaces()
	if err != nil {
		return map[string]any{
			"interfaces": []networkInterfaceFact{},
		}
	}

	facts := make([]networkInterfaceFact, 0, 8)
	var suggestedPrivate, suggestedTunnel, suggestedPublic string

	for _, iface := range interfaces {
		if iface.Flags&net.FlagUp == 0 || iface.Flags&net.FlagLoopback != 0 {
			continue
		}
		if shouldSkipInterface(iface.Name) {
			continue
		}

		addrs, err := iface.Addrs()
		if err != nil {
			continue
		}

		for _, addr := range addrs {
			ipNet, ok := addr.(*net.IPNet)
			if !ok || ipNet.IP == nil {
				continue
			}

			parsed, ok := netip.AddrFromSlice(ipNet.IP)
			if !ok {
				continue
			}
			parsed = parsed.Unmap()
			if !parsed.IsGlobalUnicast() || parsed.IsLinkLocalUnicast() || parsed.IsLinkLocalMulticast() {
				continue
			}

			scope := classifyAddressScope(iface.Name, parsed)
			family := "ipv4"
			if parsed.Is6() {
				family = "ipv6"
			}

			ipStr := parsed.String()
			facts = append(facts, networkInterfaceFact{
				Name:   iface.Name,
				IP:     ipStr,
				Scope:  scope,
				Family: family,
			})

			switch scope {
			case "tunnel":
				suggestedTunnel = pickPreferredIP(suggestedTunnel, ipStr, parsed.Is4())
			case "lan":
				suggestedPrivate = pickPreferredIP(suggestedPrivate, ipStr, parsed.Is4())
			case "public":
				suggestedPublic = pickPreferredIP(suggestedPublic, ipStr, parsed.Is4())
			}
		}
	}

	sort.Slice(facts, func(i, j int) bool {
		if facts[i].Scope != facts[j].Scope {
			return facts[i].Scope < facts[j].Scope
		}
		if facts[i].Name != facts[j].Name {
			return facts[i].Name < facts[j].Name
		}
		return facts[i].IP < facts[j].IP
	})

	result := map[string]any{
		"interfaces": facts,
	}
	if suggestedPrivate != "" {
		result["suggestedPrivateIp"] = suggestedPrivate
	}
	if suggestedTunnel != "" {
		result["suggestedTunnelIp"] = suggestedTunnel
	}
	if suggestedPublic != "" {
		result["suggestedPublicIp"] = suggestedPublic
	}
	return result
}

func shouldSkipInterface(name string) bool {
	lower := strings.ToLower(strings.TrimSpace(name))
	if lower == "" || lower == "lo" {
		return true
	}
	for _, prefix := range []string{"veth", "docker", "br-", "cni", "flannel", "cali", "virbr", "kube"} {
		if strings.HasPrefix(lower, prefix) {
			return true
		}
	}
	return false
}

func classifyAddressScope(ifaceName string, addr netip.Addr) string {
	lower := strings.ToLower(ifaceName)
	for _, prefix := range []string{"wg", "tailscale", "zt", "tun", "utun", "wireguard"} {
		if strings.HasPrefix(lower, prefix) {
			return "tunnel"
		}
	}
	if addr.Is4() && cgnatPrefix.Contains(addr) {
		return "tunnel"
	}
	if addr.IsPrivate() {
		return "lan"
	}
	return "public"
}

func pickPreferredIP(current, candidate string, candidateIsV4 bool) string {
	if current == "" {
		return candidate
	}
	if candidateIsV4 && strings.Contains(current, ":") {
		return candidate
	}
	return current
}
