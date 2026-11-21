/**
 * The C-bracket and pin from the Cardo mark, used as the interface pivot.
 * It sits on the hinge line, so the pin becomes part of the line.
 */
export function PivotMark({ size = 14, className }: { size?: number; className?: string }) {
  return (
    <svg
      viewBox="0 0 64 64"
      width={size}
      height={size}
      aria-hidden="true"
      focusable="false"
      className={className}
      style={{ display: "block" }}
    >
      <g fill="currentColor">
        <path d="M47 8H24c-2.65 0-5.2 1.05-7.07 2.93l-8 8A10 10 0 0 0 6 26v12c0 2.65 1.05 5.2 2.93 7.07l8 8A10 10 0 0 0 24 56h23l10-10H25.3a4 4 0 0 1-2.83-1.17l-5.3-5.3A4 4 0 0 1 16 36.7v-9.4a4 4 0 0 1 1.17-2.83l5.3-5.3A4 4 0 0 1 25.3 18H57Z" />
        <path d="M46 22h6l3 3v14l-3 3h-6l-3-3V25Z" />
      </g>
    </svg>
  );
}
