import { Link } from 'react-router-dom';

interface BrandProps {
  /** 产品字标固定为 MC609；平台名称由外壳单独展示。 */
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
  const content = (
    <>
      <BrandMark />
      <span className="brand-name">MC609</span>
    </>
  );

  return link ? (
    <Link className="brand" to={to} aria-label="MC609 首页">
      {content}
    </Link>
  ) : (
    <span className="brand">{content}</span>
  );
}
