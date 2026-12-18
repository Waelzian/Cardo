package apisixtpl

import (
	"strconv"

	"gopkg.in/yaml.v3"
)

// SetSsl 设置 APISIX 的 apisix.ssl.enable 与 listen 端口列表。
func (d *Document) SetSsl(enabled bool, listen []int) {
	apisix := d.Apisix()
	ssl := ensureMapping(apisix, "ssl")
	replaceMappingValue(ssl, "enable", boolScalar(enabled))

	sequence := &yaml.Node{Kind: yaml.SequenceNode, Tag: "!!seq"}
	for _, port := range listen {
		item := &yaml.Node{Kind: yaml.MappingNode, Tag: "!!map"}
		item.Content = append(item.Content, scalar("port"), intScalar(port))
		sequence.Content = append(sequence.Content, item)
	}
	replaceMappingValue(ssl, "listen", sequence)
}

// SslSettings 读取 apisix.ssl.enable 与 listen 端口列表；兼容标量与 mapping 写法。
func (d *Document) SslSettings() (bool, []int) {
	apisix := d.Apisix()
	ssl := mappingGet(apisix, "ssl")
	if ssl == nil || ssl.Kind != yaml.MappingNode {
		return false, nil
	}

	enabled := boolValue(mappingGet(ssl, "enable"))
	listenNode := mappingGet(ssl, "listen")
	if listenNode == nil || listenNode.Kind != yaml.SequenceNode {
		return enabled, nil
	}

	ports := make([]int, 0, len(listenNode.Content))
	for _, item := range listenNode.Content {
		if item.Kind == yaml.ScalarNode {
			if port, err := strconv.Atoi(item.Value); err == nil {
				ports = append(ports, port)
			}
			continue
		}
		if item.Kind == yaml.MappingNode {
			portNode := mappingGet(item, "port")
			if portNode != nil {
				if port, err := strconv.Atoi(portNode.Value); err == nil {
					ports = append(ports, port)
				}
			}
		}
	}

	return enabled, ports
}
