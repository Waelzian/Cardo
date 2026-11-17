import { Link } from 'react-router-dom';

interface BrandProps {
  /** 品牌只以图形呈现，不显示文字。 */
  to?: string;
  link?: boolean;
}

export function BrandMark({ size = 24 }: { size?: number }) {
  return (
    <img
      className="brand-mark"
      src="/assets/logo-mc609.png"
      alt=""
      width={size}
      height={size}
      style={{ width: size, height: size }}
    />
  );
}

export default function Brand({ to = '/', link = true }: BrandProps) {
  const content = <BrandMark />;

  return link ? (
    <Link className="brand" to={to} aria-label="MC609 首页">
      {content}
    </Link>
  ) : (
    <span className="brand">{content}</span>
  );
}
