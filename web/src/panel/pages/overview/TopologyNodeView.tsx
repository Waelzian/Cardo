import { Handle, Position, type NodeProps } from "@xyflow/react";
import { TopologyGlyph } from "./TopologyIcons";
import type { TopologyNode } from "./topologyTypes";

/**
 * 无卡片外壳的矢量节点：图标 + 名称 + 一行等宽关键数值。
 * 单击选中并打开检视，双击直接进入详情页。
 */
export function TopologyNodeView({ data }: NodeProps<TopologyNode>) {
  const { kind, title, subtitle, badge, tone, load, selected, onActivate, onOpen } = data;

  return (
    <>
      <button
        type="button"
        className="topo-node"
        data-kind={kind}
        data-tone={tone}
        data-selected={selected ? "true" : undefined}
        title={`${title} · ${subtitle}`}
        aria-label={badge ? `${title}，${badge}` : title}
        onClick={(event) => {
          event.stopPropagation();
          onActivate();
        }}
        onDoubleClick={(event) => {
          event.stopPropagation();
          onOpen();
        }}
      >
        <span className="topo-node__halo" aria-hidden="true" />
        <span className="topo-node__glyph">
          <TopologyGlyph kind={kind} load={load} />
        </span>
        <span className="topo-node__name">{title}</span>
        {badge ? <span className="topo-node__badge">{badge}</span> : null}
      </button>
      <Handle className="topo-node__handle" type="target" position={Position.Left} isConnectable={false} />
      <Handle className="topo-node__handle" type="source" position={Position.Right} isConnectable={false} />
    </>
  );
}
