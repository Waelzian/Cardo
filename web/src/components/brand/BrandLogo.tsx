type Props = {
  lang: "zh" | "en";
  height?: number;
  className?: string;
  iconOnly?: boolean;
};

/**
 * The supplied Cardo lockup. The C-bracket and pin are the hinge; on the dark
 * surface the lockup renders all-white in the neutral ink.
 */
export function BrandLogo({ lang, height = 26, className, iconOnly = false }: Props) {
  const zh = lang === "zh";

  if (iconOnly) {
    return (
      <svg
        viewBox="0 0 64 64"
        height={height}
        role="img"
        aria-label="Cardo"
        className={className}
        style={{ height, width: "auto", display: "block" }}
      >
        <title>Cardo</title>
        <g className="brand-icon">
          <path d="M47 8H24c-2.65 0-5.2 1.05-7.07 2.93l-8 8A10 10 0 0 0 6 26v12c0 2.65 1.05 5.2 2.93 7.07l8 8A10 10 0 0 0 24 56h23l10-10H25.3a4 4 0 0 1-2.83-1.17l-5.3-5.3A4 4 0 0 1 16 36.7v-9.4a4 4 0 0 1 1.17-2.83l5.3-5.3A4 4 0 0 1 25.3 18H57Z" />
          <path d="M46 22h6l3 3v14l-3 3h-6l-3-3V25Z" />
        </g>
      </svg>
    );
  }

  return (
    <svg
      viewBox={zh ? "0 0 317 64" : "0 0 252 64"}
      height={height}
      role="img"
      aria-label={zh ? "Cardo 枢" : "Cardo"}
      className={className}
      style={{ height, width: "auto", display: "block" }}
    >
      <title>{zh ? "Cardo 枢" : "Cardo"}</title>
      <g className="brand-icon">
        <path d="M47 8H24c-2.65 0-5.2 1.05-7.07 2.93l-8 8A10 10 0 0 0 6 26v12c0 2.65 1.05 5.2 2.93 7.07l8 8A10 10 0 0 0 24 56h23l10-10H25.3a4 4 0 0 1-2.83-1.17l-5.3-5.3A4 4 0 0 1 16 36.7v-9.4a4 4 0 0 1 1.17-2.83l5.3-5.3A4 4 0 0 1 25.3 18H57Z" />
        <path d="M46 22h6l3 3v14l-3 3h-6l-3-3V25Z" />
      </g>
      <g transform="translate(75 7)" className="brand-word">
        <path d="M37 9.7 32 15a14.9 14.9 0 1 0 0 21l5 5.3a22.2 22.2 0 1 1 0-31.6Z" />
        <path
          fillRule="evenodd"
          d="M43 19.9c3.48-3.44 7.87-5.1 13-5.1 8.25 0 13.5 4.43 13.5 12.18V46h-6.8v-3.36c-2.37 2.58-5.66 3.99-9.63 3.99-6.51 0-11.07-3.7-11.07-9.21 0-5.91 4.74-9.42 11.85-9.42h8.62v-1.15c0-3.67-2.44-5.71-6.72-5.71-3.46 0-6.38 1.16-8.95 3.38ZM62.47 33.05H54.7c-3.69 0-5.7 1.35-5.7 3.76 0 2.38 2.03 3.81 5.32 3.81 4.61 0 8.15-2.51 8.15-6.37Z"
        />
        <path d="M78 15.4h6.88v4.39c1.91-3.1 5.01-4.9 8.89-4.9 1.19 0 2.2.09 3.31.36l-1.2 6.61a11.5 11.5 0 0 0-2.72-.32c-4.99 0-8.08 3.34-8.08 8.9V46H78Z" />
        <path
          fillRule="evenodd"
          d="M124.1 4h7.1v42h-6.9v-4.07c-2.25 2.93-5.9 4.7-10.14 4.7-8.58 0-14.97-6.59-14.97-15.92s6.39-15.91 14.97-15.91c4.07 0 7.62 1.64 9.94 4.43Zm-8.72 17.3c-5.22 0-8.97 3.91-8.97 9.41s3.75 9.42 8.97 9.42 8.97-3.92 8.97-9.42-3.75-9.41-8.97-9.41Z"
        />
        <path
          fillRule="evenodd"
          d="M154.48 14.8c9.36 0 16.3 6.7 16.3 15.91s-6.94 15.92-16.3 15.92-16.3-6.7-16.3-15.92 6.94-15.91 16.3-15.91Zm0 6.5c-5.26 0-9.08 3.91-9.08 9.41s3.82 9.42 9.08 9.42 9.08-3.92 9.08-9.42-3.82-9.41-9.08-9.41Z"
        />
      </g>
      {zh && (
        <g
          transform="translate(259 6)"
          fill="none"
          strokeWidth="3.75"
          strokeLinecap="round"
          strokeLinejoin="round"
          className="brand-han"
        >
          <path d="M3 16h19M13 6v42M13 17C11 26 7 34 2 39M14 22l8 10M48 8H27v37h22M33 17c5 4 10 10 13 17M45 15c-2 8-6 14-14 21" />
        </g>
      )}
    </svg>
  );
}
