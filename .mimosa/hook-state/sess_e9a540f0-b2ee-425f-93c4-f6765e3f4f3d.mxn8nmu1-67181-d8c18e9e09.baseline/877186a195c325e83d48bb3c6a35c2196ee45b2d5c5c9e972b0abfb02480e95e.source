package apisixtpl

import (
	"crypto/sha256"
	"encoding/hex"
	"fmt"
	"strconv"

	"cardo-agent/internal/api"
	"gopkg.in/yaml.v3"
)

type Document struct {
	root *yaml.Node
}

func Parse(data []byte) (*Document, error) {
	var root yaml.Node
	if err := yaml.Unmarshal(data, &root); err != nil {
		return nil, fmt.Errorf("解析 config.yaml 失败: %w", err)
	}
	if root.Kind != yaml.DocumentNode || len(root.Content) == 0 {
		return nil, fmt.Errorf("config.yaml 结构不合法")
	}
	return &Document{root: &root}, nil
}

func (d *Document) Bytes() ([]byte, error) {
	return yaml.Marshal(d.root)
}

func (d *Document) Hash() string {
	data, _ := d.Bytes()
	sum := sha256.Sum256(data)
	return hex.EncodeToString(sum[:])
}

func (d *Document) Root() *yaml.Node {
	return d.root.Content[0]
}

func (d *Document) Apisix() *yaml.Node {
	return ensureMapping(d.Root(), "apisix")
}

func (d *Document) EnsureExtraLuaPath(path string) {
	apisix := d.Apisix()
	key := "extra_lua_path"
	existing := mappingGet(apisix, key)
	if existing == nil {
		apisix.Content = append(apisix.Content, scalar("extra_lua_path"), scalar(path))
		return
	}
	if existing.Kind == yaml.ScalarNode {
		if existing.Value == "" {
			existing.Value = path
		} else if !contains(existing.Value, path) {
			existing.Value = existing.Value + ";" + path
		}
	}
}

func (d *Document) EnablePlugin(name string, stream bool, known []string) {
	apisix := d.Root()
	key := "plugins"
	if stream {
		key = "stream_plugins"
	}

	list := mappingGet(apisix, key)
	if list == nil {
		list = &yaml.Node{Kind: yaml.SequenceNode, Tag: "!!seq"}
		for _, item := range known {
			if item != "" && item != name {
				list.Content = append(list.Content, scalar(item))
			}
		}
		apisix.Content = append(apisix.Content, scalar(key), list)
	}
	if list.Kind != yaml.SequenceNode {
		return
	}
	for _, item := range list.Content {
		if item.Value == name {
			return
		}
	}
	list.Content = append(list.Content, scalar(name))
}

func (d *Document) DisablePlugin(name string, stream bool) {
	apisix := d.Root()
	key := "plugins"
	if stream {
		key = "stream_plugins"
	}
	list := mappingGet(apisix, key)
	if list == nil || list.Kind != yaml.SequenceNode {
		return
	}
	filtered := list.Content[:0]
	for _, item := range list.Content {
		if item.Value != name {
			filtered = append(filtered, item)
		}
	}
	list.Content = filtered
}

func (d *Document) PluginLists() (http []string, stream []string) {
	apisix := d.Root()
	for _, item := range sequenceValues(mappingGet(apisix, "plugins")) {
		http = append(http, item)
	}
	for _, item := range sequenceValues(mappingGet(apisix, "stream_plugins")) {
		stream = append(stream, item)
	}
	return http, stream
}

func (d *Document) SetStreamListeners(listeners []api.Listener) {
	apisix := d.Apisix()
	proxy := &yaml.Node{Kind: yaml.MappingNode, Tag: "!!map"}
	tcp := &yaml.Node{Kind: yaml.SequenceNode, Tag: "!!seq"}
	udp := &yaml.Node{Kind: yaml.SequenceNode, Tag: "!!seq"}

	for _, listener := range listeners {
		if listener.Protocol == "udp" {
			udp.Content = append(udp.Content, intScalar(listener.Port))
			continue
		}
		item := &yaml.Node{Kind: yaml.MappingNode, Tag: "!!map"}
		item.Content = append(item.Content, scalar("addr"), intScalar(listener.Port))
		if listener.Tls {
			item.Content = append(item.Content, scalar("tls"), boolScalar(true))
		}
		if listener.TlsPassthrough {
			item.Content = append(item.Content, scalar("tls_passthrough"), boolScalar(true))
		}
		tcp.Content = append(tcp.Content, item)
	}

	if len(tcp.Content) > 0 {
		proxy.Content = append(proxy.Content, scalar("tcp"), tcp)
	}
	if len(udp.Content) > 0 {
		proxy.Content = append(proxy.Content, scalar("udp"), udp)
	}
	replaceMappingValue(apisix, "stream_proxy", proxy)

	mode := mappingGet(apisix, "proxy_mode")
	if mode == nil {
		apisix.Content = append(apisix.Content, scalar("proxy_mode"), scalar("http&stream"))
	} else if !contains(mode.Value, "stream") {
		mode.Value = "http&stream"
	}
}

func (d *Document) StreamListeners() []api.Listener {
	apisix := d.Apisix()
	proxy := mappingGet(apisix, "stream_proxy")
	if proxy == nil || proxy.Kind != yaml.MappingNode {
		return nil
	}

	var listeners []api.Listener
	tcp := mappingGet(proxy, "tcp")
	if tcp != nil {
		for _, item := range tcp.Content {
			if item.Kind == yaml.ScalarNode {
				if port, err := strconv.Atoi(item.Value); err == nil {
					listeners = append(listeners, api.Listener{Protocol: "tcp", Port: port})
				}
				continue
			}
			if item.Kind == yaml.MappingNode {
				addr := mappingGet(item, "addr")
				if addr == nil {
					continue
				}
				port, err := strconv.Atoi(addr.Value)
				if err != nil {
					continue
				}
				listeners = append(listeners, api.Listener{
					Protocol:       "tcp",
					Port:           port,
					Tls:            boolValue(mappingGet(item, "tls")),
					TlsPassthrough: boolValue(mappingGet(item, "tls_passthrough")),
				})
			}
		}
	}
	udp := mappingGet(proxy, "udp")
	if udp != nil {
		for _, item := range udp.Content {
			if port, err := strconv.Atoi(item.Value); err == nil {
				listeners = append(listeners, api.Listener{Protocol: "udp", Port: port})
			}
		}
	}
	return listeners
}

func ensureMapping(parent *yaml.Node, key string) *yaml.Node {
	if existing := mappingGet(parent, key); existing != nil {
		if existing.Kind != yaml.MappingNode {
			existing.Kind = yaml.MappingNode
			existing.Tag = "!!map"
			existing.Content = nil
		}
		return existing
	}
	node := &yaml.Node{Kind: yaml.MappingNode, Tag: "!!map"}
	parent.Content = append(parent.Content, scalar(key), node)
	return node
}

func mappingGet(node *yaml.Node, key string) *yaml.Node {
	if node == nil || node.Kind != yaml.MappingNode {
		return nil
	}
	for i := 0; i+1 < len(node.Content); i += 2 {
		if node.Content[i].Value == key {
			return node.Content[i+1]
		}
	}
	return nil
}

func replaceMappingValue(parent *yaml.Node, key string, value *yaml.Node) {
	for i := 0; i+1 < len(parent.Content); i += 2 {
		if parent.Content[i].Value == key {
			parent.Content[i+1] = value
			return
		}
	}
	parent.Content = append(parent.Content, scalar(key), value)
}

func sequenceValues(node *yaml.Node) []string {
	if node == nil || node.Kind != yaml.SequenceNode {
		return nil
	}
	values := make([]string, 0, len(node.Content))
	for _, item := range node.Content {
		if item.Kind == yaml.ScalarNode {
			values = append(values, item.Value)
		}
	}
	return values
}

func scalar(value string) *yaml.Node {
	return &yaml.Node{Kind: yaml.ScalarNode, Tag: "!!str", Value: value}
}

func intScalar(value int) *yaml.Node {
	return &yaml.Node{Kind: yaml.ScalarNode, Tag: "!!int", Value: strconv.Itoa(value)}
}

func boolScalar(value bool) *yaml.Node {
	return &yaml.Node{Kind: yaml.ScalarNode, Tag: "!!bool", Value: strconv.FormatBool(value)}
}

func boolValue(node *yaml.Node) bool {
	return node != nil && (node.Value == "true" || node.Value == "True")
}

func contains(value, part string) bool {
	return len(part) > 0 && len(value) >= len(part) && (func() bool {
		for i := 0; i+len(part) <= len(value); i++ {
			if value[i:i+len(part)] == part {
				return true
			}
		}
		return false
	})()
}
