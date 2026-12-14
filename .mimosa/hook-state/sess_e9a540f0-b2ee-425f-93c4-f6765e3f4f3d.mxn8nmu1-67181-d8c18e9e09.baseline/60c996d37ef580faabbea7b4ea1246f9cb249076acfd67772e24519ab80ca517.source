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
  const [path, labelX, labelY] = getBezierPath({
    sourceX,
    sourceY,
    sourcePosition,
    targetX,
    targetY,
    targetPosition,
    curvature: 0.28,
  });

  return (
    <>
      <BaseEdge
        id={id}
        path={path}
        markerEnd={markerEnd}
        style={{
          stroke: STROKE[tone],
          strokeWidth: width,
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
            className="topo-edge__label"
            style={{ transform: `translate(-50%, -50%) translate(${labelX}px, ${labelY}px)` }}
          >
            {data.label}
          </div>
        </EdgeLabelRenderer>
      ) : null}
    </>
  );
}
