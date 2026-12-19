import { BaseEdge, EdgeLabelRenderer, getBezierPath, type EdgeProps } from "@xyflow/react";
import type { TopologyEdge, TopologyTone } from "./topologyTypes";

const STROKE: Record<TopologyTone, string> = {
  ok: "var(--c-ok-dot)",
  warn: "var(--c-warn-dot)",
  danger: "var(--c-err-dot)",
  idle: "var(--c-border-strong)",
};

export function TopologyEdgeView({
  id,
  sourceX,
  sourceY,
  targetX,
  targetY,
  sourcePosition,
  targetPosition,
  data,
  markerEnd,
}: EdgeProps<TopologyEdge>) {
  const tone = data?.tone ?? "idle";
  const width = data?.width ?? 1.4;
  const selected = data?.selected === true;
  const [path, labelX, labelY] = getBezierPath({
    sourceX,
    sourceY,
    sourcePosition,
    targetX,
    targetY,
    targetPosition,
    curvature: data?.relationKey === "sourceApp" ? 0.42 : 0.28,
  });

  return (
    <>
      {selected ? (
        <path
          className="topo-edge__select-halo"
          d={path}
          style={{ stroke: STROKE[tone], strokeWidth: width + 7 }}
          aria-hidden="true"
        />
      ) : null}
      <BaseEdge
        id={id}
        path={path}
        markerEnd={markerEnd}
        className={selected ? "topo-edge topo-edge--selected" : "topo-edge"}
        style={{
          stroke: selected ? "var(--c-accent)" : STROKE[tone],
          strokeWidth: selected ? width + 0.6 : width,
          strokeDasharray: data?.dashed ? "5 5" : undefined,
          opacity: tone === "idle" ? 0.72 : 0.94,
        }}
      />
      {data?.active ? (
        <path
          className="topo-edge__pulse"
          d={path}
          style={{ stroke: STROKE[tone], strokeWidth: width }}
          aria-hidden="true"
        />
      ) : null}
      {data?.label ? (
        <EdgeLabelRenderer>
          <div
            className={selected ? "topo-edge__label topo-edge__label--selected" : "topo-edge__label"}
            style={{ transform: `translate(-50%, -50%) translate(${labelX}px, ${labelY}px)` }}
          >
            {data.label}
          </div>
        </EdgeLabelRenderer>
      ) : null}
    </>
  );
}
