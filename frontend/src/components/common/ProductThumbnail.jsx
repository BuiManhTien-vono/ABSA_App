import { useState } from 'react';
import { Package } from 'lucide-react';

export default function ProductThumbnail({
  src,
  alt = 'Sản phẩm',
  height = 170,
  width = '100%',
  borderRadius = 10,
  style = {},
}) {
  const [failed, setFailed] = useState(false);

  if (!src || failed) {
    return (
      <div
        style={{
          width,
          height,
          borderRadius,
          background: 'linear-gradient(135deg, #f1f5f9, #e2e8f0)',
          display: 'flex',
          alignItems: 'center',
          justifyContent: 'center',
          color: '#94a3b8',
          flexShrink: 0,
          ...style,
        }}
      >
        <Package size={32} />
      </div>
    );
  }

  return (
    <div
      style={{
        width,
        height,
        borderRadius,
        overflow: 'hidden',
        background: '#f8fafc',
        border: '1px solid #f1f5f9',
        flexShrink: 0,
        ...style,
      }}
    >
      <img
        src={src}
        alt={alt}
        loading="lazy"
        onError={() => setFailed(true)}
        style={{
          width: '100%',
          height: '100%',
          objectFit: 'cover',
          display: 'block',
        }}
      />
    </div>
  );
}
