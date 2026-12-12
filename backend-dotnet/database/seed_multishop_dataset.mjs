/**
 * Multi-Shop Realistic Dataset Seeder for HIGEN-ABSA
 * Generates an idempotent UTF-8 SQL seed file covering:
 * - 10 shops across 4 platforms (SHOPEE, LAZADA, TIKI, TIKTOK_SHOP)
 * - 40 products with verified product thumbnails (ImageUrl)
 * - 80 customers across risk tiers (NORMAL, VIP, HIGH, POTENTIAL_BOMMER)
 * - 360 organic Vietnamese e-commerce reviews (POS/NEU/NEG/MIXED/QA/SPAM) + Outbox events for ViSoBERT-ABSA inference
 *
 * Usage:
 *   node backend-dotnet/database/seed_multishop_dataset.mjs [output.sql]
 *   docker cp seed_multishop_dataset.sql higen-sqlserver:/tmp/seed.sql
 *   docker exec higen-sqlserver /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "HigenAbsa@2026!" -C -d HigenAbsaDb -f 65001 -i /tmp/seed.sql
 */
import crypto from 'crypto';
import fs from 'fs';
import path from 'path';
import { fileURLToPath } from 'url';

const PRODUCT_IMAGES = {
  'HIGEN-AIR-01': 'https://images.unsplash.com/photo-1505740420928-5e560c06d30e?auto=format&fit=crop&w=600&q=80',
  'HIGEN-PWR-20K': 'https://images.unsplash.com/photo-1609091839311-d5365f9ff1c5?auto=format&fit=crop&w=600&q=80',
  'HIGEN-SPK-02': 'https://images.unsplash.com/photo-1608043152269-423dbba4e7e1?auto=format&fit=crop&w=600&q=80',
  'HIGEN-CAB-100W': 'https://images.unsplash.com/photo-1583863788434-e58a36330cf0?auto=format&fit=crop&w=600&q=80',
  'TZ-KBD-75': 'https://images.unsplash.com/photo-1595225476474-87563907a212?auto=format&fit=crop&w=600&q=80',
  'TZ-MSE-3395': 'https://images.unsplash.com/photo-1527864550417-7fd91fc51a46?auto=format&fit=crop&w=600&q=80',
  'TZ-PAD-XL': 'https://images.unsplash.com/photo-1616588589676-62b3bd4ff6d2?auto=format&fit=crop&w=600&q=80',
  'TZ-HDS-71': 'https://images.unsplash.com/photo-1599669454699-248893623440?auto=format&fit=crop&w=600&q=80',
  'LM-SRM-B5': 'https://images.unsplash.com/photo-1620916566398-39f1143ab7be?auto=format&fit=crop&w=600&q=80',
  'LM-SUN-50': 'https://images.unsplash.com/photo-1556228720-195a672e8a03?auto=format&fit=crop&w=600&q=80',
  'LM-CLN-150': 'https://images.unsplash.com/photo-1556228578-0d85b1a4d571?auto=format&fit=crop&w=600&q=80',
  'LM-LIP-08': 'https://images.unsplash.com/photo-1586495777744-4413f21062fa?auto=format&fit=crop&w=600&q=80',
  'UW-JKT-01': 'https://images.unsplash.com/photo-1551028719-00167b16eac5?auto=format&fit=crop&w=600&q=80',
  'UW-TEE-250': 'https://images.unsplash.com/photo-1521572163474-6864f9cf17ab?auto=format&fit=crop&w=600&q=80',
  'UW-PNT-CRG': 'https://images.unsplash.com/photo-1624378439575-d8705ad7ae80?auto=format&fit=crop&w=600&q=80',
  'UW-CAP-04': 'https://images.unsplash.com/photo-1588850561407-ed78c282e89b?auto=format&fit=crop&w=600&q=80',
  'EM-AFR-65L': 'https://images.unsplash.com/photo-1585515320310-259814833e62?auto=format&fit=crop&w=600&q=80',
  'EM-VAC-PRO': 'https://images.unsplash.com/photo-1558317374-067fb5f30001?auto=format&fit=crop&w=600&q=80',
  'EM-AIR-H13': 'https://images.unsplash.com/photo-1585771724684-38269d6639fd?auto=format&fit=crop&w=600&q=80',
  'EM-KET-18L': 'https://images.unsplash.com/photo-1594212699903-ec8a3eca50f5?auto=format&fit=crop&w=600&q=80',
  'FH-BTL-900': 'https://images.unsplash.com/photo-1602143407151-7111542de6e8?auto=format&fit=crop&w=600&q=80',
  'FH-LMP-LED': 'https://images.unsplash.com/photo-1507473885765-e6ed057f782c?auto=format&fit=crop&w=600&q=80',
  'FH-FAN-5K': 'https://images.unsplash.com/photo-1618941716939-553df3c6c278?auto=format&fit=crop&w=600&q=80',
  'FH-BOX-3T': 'https://images.unsplash.com/photo-1546069901-ba9599a7e63c?auto=format&fit=crop&w=600&q=80',
  'TB-BK-AI26': 'https://images.unsplash.com/photo-1544947950-fa07a98d237f?auto=format&fit=crop&w=600&q=80',
  'TB-BAG-156': 'https://images.unsplash.com/photo-1553062407-98eeb64c6a62?auto=format&fit=crop&w=600&q=80',
  'TB-NTB-A5': 'https://images.unsplash.com/photo-1531346878377-a5be20888e57?auto=format&fit=crop&w=600&q=80',
  'TB-PEN-12': 'https://images.unsplash.com/photo-1583485088034-697b5bc54ccd?auto=format&fit=crop&w=600&q=80',
  'VH-WHEY-2L': 'https://images.unsplash.com/photo-1593095948071-474c5cc2989d?auto=format&fit=crop&w=600&q=80',
  'VH-OMG-180': 'https://images.unsplash.com/photo-1584308666744-24d5c474f2ae?auto=format&fit=crop&w=600&q=80',
  'VH-MAT-8MM': 'https://images.unsplash.com/photo-1592432678016-e910b452f9a2?auto=format&fit=crop&w=600&q=80',
  'VH-SHK-700': 'https://images.unsplash.com/photo-1575311373937-040b8e1fd5b6?auto=format&fit=crop&w=600&q=80',
  'TT-DRS-09': 'https://images.unsplash.com/photo-1595777457583-95e059d581b8?auto=format&fit=crop&w=600&q=80',
  'TT-BAG-CRB': 'https://images.unsplash.com/photo-1548036328-c9fa89d128fa?auto=format&fit=crop&w=600&q=80',
  'TT-SNK-05': 'https://images.unsplash.com/photo-1542291026-7eec264c27ff?auto=format&fit=crop&w=600&q=80',
  'TT-GLS-UV': 'https://images.unsplash.com/photo-1511499767150-a48a237f0083?auto=format&fit=crop&w=600&q=80',
  'KC-DPR-L54': 'https://images.unsplash.com/photo-1515488042361-ee00e0ddd4e4?auto=format&fit=crop&w=600&q=80',
  'KC-BTL-PPSU': 'https://images.unsplash.com/photo-1584839404042-8bc21d240e91?auto=format&fit=crop&w=600&q=80',
  'KC-TOY-WOD': 'https://images.unsplash.com/photo-1596461404969-9ae70f2830c1?auto=format&fit=crop&w=600&q=80',
  'KC-WIP-100': 'https://images.unsplash.com/photo-1522771930-78848d9293e8?auto=format&fit=crop&w=600&q=80',
};

const TENANT_ID = '00000000-0000-0000-0000-000000000001';
const EXISTING_STORE_ID = '22222222-2222-2222-2222-222222222222';
const EXISTING_PRODUCT_ID = '33333333-3333-3333-3333-333333333333';
const ADMIN_USER_ID = '11111111-1111-1111-1111-111111111111';

// Seeded PRNG (mulberry32) so results are rich yet reproducible
let seed = 20261212;
function rand() {
  let t = (seed += 0x6d2b79f5);
  t = Math.imul(t ^ (t >>> 15), t | 1);
  t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
  return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
}
function pick(arr) {
  return arr[Math.floor(rand() * arr.length)];
}
function randInt(min, max) {
  return Math.floor(rand() * (max - min + 1)) + min;
}
function sqlStr(s) {
  if (s === null || s === undefined) return 'NULL';
  return "N'" + String(s).replace(/'/g, "''") + "'";
}
function makeGuid(tag) {
  const hash = crypto.createHash('md5').update(tag).digest('hex');
  return `${hash.slice(0, 8)}-${hash.slice(8, 12)}-4${hash.slice(13, 16)}-a${hash.slice(17, 20)}-${hash.slice(20, 32)}`;
}

// 10 Shops covering all 4 platforms (1=SHOPEE, 2=LAZADA, 3=TIKI, 4=TIKTOK_SHOP)
const stores = [
  {
    id: EXISTING_STORE_ID,
    existing: true,
    platformId: 1,
    platformCode: 'SHOPEE',
    name: 'HIGEN Official Store',
    code: 'HIGEN_SHOP_01',
    domain: 'tech',
    products: [
      { id: EXISTING_PRODUCT_ID, existing: true, sku: 'HIGEN-AIR-01', name: 'Tai nghe Bluetooth HIGEN AirPro Chống ồn', category: 'Thiết bị âm thanh' },
      { sku: 'HIGEN-PWR-20K', name: 'Sạc dự phòng MagSafe 20000mAh Sạc Nhanh 22.5W', category: 'Phụ kiện điện thoại' },
      { sku: 'HIGEN-SPK-02', name: 'Loa Bluetooth Di Động HIGEN SoundGo Chống Nước IPX7', category: 'Thiết bị âm thanh' },
      { sku: 'HIGEN-CAB-100W', name: 'Cáp Sạc Nhanh Type-C 100W Bọc Dù Siêu Bền 2m', category: 'Phụ kiện điện thoại' }
    ]
  },
  {
    platformId: 1,
    platformCode: 'SHOPEE',
    name: 'TechZone Gear VN',
    code: 'TECHZONE_SP_02',
    domain: 'gaming',
    products: [
      { sku: 'TZ-KBD-75', name: 'Bàn phím cơ Không dây 75% Gasket Mount Hot-Swap RGB', category: 'Thiết bị ngoại vi' },
      { sku: 'TZ-MSE-3395', name: 'Chuột Gaming Siêu Nhẹ 58g Cảm Biến PAW3395 3 Mode', category: 'Thiết bị ngoại vi' },
      { sku: 'TZ-PAD-XL', name: 'Lót chuột Gaming Khổ Lớn 900x400mm Chống Trượt Khâu Viền', category: 'Phụ kiện Gaming' },
      { sku: 'TZ-HDS-71', name: 'Tai nghe Gaming Chụp Tai Giả Lập 7.1 Mic Lọc Ồn', category: 'Thiết bị âm thanh' }
    ]
  },
  {
    platformId: 1,
    platformCode: 'SHOPEE',
    name: 'Lumina Beauty Mall',
    code: 'LUMINA_SP_03',
    domain: 'beauty',
    products: [
      { sku: 'LM-SRM-B5', name: 'Serum Phục Hồi Da Vitamin B5 + Hyaluronic Acid 30ml', category: 'Chăm sóc da mặt' },
      { sku: 'LM-SUN-50', name: 'Kem Chống Nắng Kiềm Dầu Nâng Tông SPF50+ PA++++ 50ml', category: 'Chăm sóc da mặt' },
      { sku: 'LM-CLN-150', name: 'Sữa Rửa Mặt Dịu Nhẹ pH 5.5 Dành Cho Da Nhạy Cảm 150ml', category: 'Làm sạch da' },
      { sku: 'LM-LIP-08', name: 'Son Kem Lì Mịn Môi Lumina Velvet Tint Màu Đỏ Đất', category: 'Trang điểm' }
    ]
  },
  {
    platformId: 1,
    platformCode: 'SHOPEE',
    name: 'UrbanWear Studio',
    code: 'URBAN_SP_04',
    domain: 'fashion',
    products: [
      { sku: 'UW-JKT-01', name: 'Áo Khoác Gió 2 Lớp Chống Nước Unisex Form Rộng', category: 'Thời trang nam nữ' },
      { sku: 'UW-TEE-250', name: 'Áo Thun Cotton 250GSM Dày Dặn Form Boxy Basic', category: 'Thời trang nam nữ' },
      { sku: 'UW-PNT-CRG', name: 'Quần Kaki Túi Hộp Ống Rộng Phong Cách Streetwear', category: 'Thời trang nam nữ' },
      { sku: 'UW-CAP-04', name: 'Mũ Lưỡi Trai Thêu Chữ Nổi Vải Cotton Wash Cổ Điển', category: 'Phụ kiện thời trang' }
    ]
  },
  {
    platformId: 2,
    platformCode: 'LAZADA',
    name: 'ElectroMart Flagship',
    code: 'ELECTRO_LZ_01',
    domain: 'appliance',
    products: [
      { sku: 'EM-AFR-65L', name: 'Nồi Chiên Không Dầu Điện Tử 6.5L Cửa Kính Quan Sát', category: 'Thiết bị nhà bếp' },
      { sku: 'EM-VAC-PRO', name: 'Máy Hút Bụi Cầm Tay Không Dây Lực Hút 22000Pa', category: 'Điện gia dụng' },
      { sku: 'EM-AIR-H13', name: 'Máy Lọc Không Khí Phòng Ngủ Bộ Lọc HEPA H13 Siêu Êm', category: 'Điện gia dụng' },
      { sku: 'EM-KET-18L', name: 'Ấm Siêu Tốc Inox 304 2 Lớp Chống Bỏng 1.8L Tự Ngắt', category: 'Thiết bị nhà bếp' }
    ]
  },
  {
    platformId: 2,
    platformCode: 'LAZADA',
    name: 'FreshHome Living',
    code: 'FRESH_LZ_02',
    domain: 'home',
    products: [
      { sku: 'FH-BTL-900', name: 'Bình Giữ Nhiệt Inox 316 Dung Tích 900ml Kèm Ống Hút', category: 'Đồ gia dụng' },
      { sku: 'FH-LMP-LED', name: 'Đèn Bàn Học Chống Cận LED 3 Chế Độ Sáng Cảm Ứng', category: 'Thiết bị chiếu sáng' },
      { sku: 'FH-FAN-5K', name: 'Quạt Tích Điện Mini Để Bàn Pin 5000mAh Gấp Gọn', category: 'Đồ gia dụng' },
      { sku: 'FH-BOX-3T', name: 'Hộp Cơm Giữ Nhiệt 3 Tầng Inox Kèm Túi Vải Chống Thấm', category: 'Đồ dùng nhà bếp' }
    ]
  },
  {
    platformId: 3,
    platformCode: 'TIKI',
    name: 'TikiBook & Stationery Hub',
    code: 'TIKIBOOK_TK_01',
    domain: 'books',
    products: [
      { sku: 'TB-BK-AI26', name: 'Sách Tư Duy Hệ Thống & Ứng Dụng AI Trong Kinh Doanh (Bìa Cứng)', category: 'Sách kinh tế' },
      { sku: 'TB-BAG-156', name: 'Balo Laptop 15.6 Inch Chống Sốc Chống Thấm Có Cổng Sạc USB', category: 'Túi & Balo' },
      { sku: 'TB-NTB-A5', name: 'Bộ 5 Sổ Tay Bìa Da A5 Giấy Kem Chống Lóa 100gsm', category: 'Văn phòng phẩm' },
      { sku: 'TB-PEN-12', name: 'Hộp 12 Bút Gel Ký Tên Ngòi 0.5mm Mực Khô Nhanh Cao Cấp', category: 'Văn phòng phẩm' }
    ]
  },
  {
    platformId: 3,
    platformCode: 'TIKI',
    name: 'VitaHealth Official',
    code: 'VITA_TK_02',
    domain: 'health',
    products: [
      { sku: 'VH-WHEY-2L', name: 'Sữa Tăng Cơ Whey Protein Isolate Vị Socola 2.27kg', category: 'Dinh dưỡng thể thao' },
      { sku: 'VH-OMG-180', name: 'Viên Uống Dầu Cá Omega-3 Tinh Khiết 1000mg Hộp 180 Viên', category: 'Chăm sóc sức khỏe' },
      { sku: 'VH-MAT-8MM', name: 'Thảm Tập Yoga TPE 2 Lớp Dày 8mm Chống Trượt Kèm Dây Đeo', category: 'Thể thao & Dã ngoại' },
      { sku: 'VH-SHK-700', name: 'Bình Lắc Thể Thao 700ml Nhựa Tritan Không BPA Có Lò Xo', category: 'Phụ kiện thể thao' }
    ]
  },
  {
    platformId: 4,
    platformCode: 'TIKTOK_SHOP',
    name: 'TrendyTok Fashion',
    code: 'TRENDY_TT_01',
    domain: 'fashion',
    products: [
      { sku: 'TT-DRS-09', name: 'Váy Babydoll Cổ Vuông Tay Phồng Vải Đũi Mát Mùa Hè', category: 'Thời trang nữ' },
      { sku: 'TT-BAG-CRB', name: 'Túi Đeo Chéo Da PU Mềm Phối Dây Xích Hàn Quốc', category: 'Túi xách nữ' },
      { sku: 'TT-SNK-05', name: 'Giày Sneaker Đế Độn 4cm Siêu Nhẹ Thoáng Khí Đi Học Đi Chơi', category: 'Giày dép' },
      { sku: 'TT-GLS-UV', name: 'Kính Mát Thời Trang Chống Tia UV400 Gọng Kim Loại Mảnh', category: 'Phụ kiện thời trang' }
    ]
  },
  {
    platformId: 4,
    platformCode: 'TIKTOK_SHOP',
    name: 'KidoCare Baby Shop',
    code: 'KIDOCARE_TT_02',
    domain: 'baby',
    products: [
      { sku: 'KC-DPR-L54', name: 'Tã Quần Siêu Mỏng Thoáng Khí KidoCare Size L (54 Miếng)', category: 'Mẹ & Bé' },
      { sku: 'KC-BTL-PPSU', name: 'Bình Sữa Nhựa PPSU Cổ Rộng Chống Đầy Hơi 240ml Cho Bé', category: 'Mẹ & Bé' },
      { sku: 'KC-TOY-WOD', name: 'Bộ Đồ Chơi Xếp Hình Gỗ Montessori Phát Triển Tư Duy 100 Chi Tiết', category: 'Đồ chơi giáo dục' },
      { sku: 'KC-WIP-100', name: 'Combo 6 Gói Khăn Ướt Không Mùi Nước Tinh Khiết Cho Trẻ Sơ Sinh', category: 'Mẹ & Bé' }
    ]
  }
];

const firstNames = [
  'Nguyễn', 'Trần', 'Lê', 'Phạm', 'Hoàng', 'Huỳnh', 'Phan', 'Vũ', 'Võ', 'Đặng',
  'Bùi', 'Đỗ', 'Hồ', 'Ngô', 'Dương', 'Lý', 'Trịnh', 'Đinh', 'Lâm', 'Mai'
];
const middleNames = ['Minh', 'Quốc', 'Thảo', 'Hoàng', 'Lan', 'Đức', 'Ngọc', 'Tuấn', 'Khánh', 'Gia', 'Thanh', 'Mỹ', 'Trọng', 'Kim', 'Quang', 'Thu', 'Anh', 'Hữu', 'Phương', 'Nhật'];
const lastNames = ['Anh', 'Bảo', 'Vy', 'Nam', 'Phương', 'Thịnh', 'Hân', 'Kiệt', 'Linh', 'Huy', 'Tùng', 'Duyên', 'Nghĩa', 'Ngân', 'Hải', 'Trang', 'Khoa', 'Nhi', 'Long', 'Hà', 'Dũng', 'Thư', 'Phúc', 'Yến'];
const handles = ['minhanh_99', 'baotran.hn', 'thaovy_official', 'hoangnam_tech', 'phuonglan.shop', 'thinhvu94', 'ngochan_cute', 'kietbui_sg', 'linhdo.review', 'huyngo2k1', 'tungduong_pro', 'duyenphan97', 'nghiavo_dn', 'nganly.beauty', 'quanghai88', 'thuha_mama'];

// Domain-specific rich Vietnamese review clauses for organic, diverse comments
const domainReviews = {
  tech: {
    pos: [
      'Âm thanh nghe cực đã, bass sâu và rõ, chống ồn chủ động hiệu quả hẳn khi đi cafe hay văn phòng.',
      'Sạc nhanh đúng chuẩn, pin trâu dùng cả tuần mới cần sạc lại, vỏ hoàn thiện nhám cầm rất sang tay.',
      'Kết nối Bluetooth ổn định không bị rớt tín hiệu, mic đàm thoại trong trẻo. Đóng gói chống sốc siêu kỹ.',
      'Hàng chính hãng nguyên seal, có tem bảo hành đầy đủ. Giao hàng nội thành chưa tới 1 ngày đã nhận được.',
      'Săn sale giá quá hời so với chất lượng mang lại, mình mua cái thứ 2 tặng người yêu rồi, rất hài lòng!',
      'Shop tư vấn nhiệt tình, hướng dẫn cách kết nối chi tiết. Phụ kiện đi kèm đầy đủ không thiếu món nào.'
    ],
    mild: [
      'Chất âm ổn áp trong tầm giá, đeo lâu không bị đau tai. Chỉ tiếc là giao hàng hơi chậm hơn dự kiến 1 ngày.',
      'Sản phẩm dùng mượt, thiết kế gọn nhẹ đẹp mắt, nhưng hộp bên ngoài bị móp nhẹ một góc do vận chuyển.',
      'Sạc nhanh khá tốt, máy ít nóng, tuy nhiên dây hơi ngắn một chút so với nhu cầu của mình. Tổng thể vẫn 4 sao.',
      'Nghe nhạc hay, pin ổn, nhưng cảm ứng chạm đôi lúc hơi nhạy quá. Shop phản hồi tin nhắn cũng khá nhanh.'
    ],
    neu: [
      'Chất lượng ở mức trung bình khá, nghe chống cháy ổn nhưng chống ồn chưa thực sự xuất sắc như quảng cáo.',
      'Hàng dùng bình thường, không có gì quá nổi bật nhưng giá này cũng chấp nhận được. Giao hàng đúng hẹn.',
      'Pin dùng tạm ổn khoảng 4-5 tiếng, thiết kế nhựa nhìn hơi nhẹ tay. Cần dùng thêm thời gian xem độ bền thế nào.',
      'Đóng gói ổn, giao đúng mẫu nhưng chất âm hơi thiên treble, bass hơi yếu. Ai không quá khó tính thì mua được.'
    ],
    neg2: [
      'Pin tụt nhanh hơn mô tả nhiều, sạc đầy mà dùng chưa được 2 tiếng đã báo yếu. Nhắn shop hỏi hỗ trợ chờ mãi mới trả lời.',
      'Kết nối hay bị chập chờn khi đi xa điện thoại hơn 3m, hộp hàng bị móp méo vì chỉ bọc 1 lớp túi nilon mỏng.',
      'Đặt màu đen mà shop giao nhầm màu trắng, muốn đổi lại thì thủ tục rườm rà mất thời gian quá.',
      'Vỏ sản phẩm có vết trầy xước nhẹ như hàng trưng bày, chất lượng hoàn thiện không xứng với giá tiền.'
    ],
    neg1: [
      'Quá thất vọng! Nhận hàng về sạc không vào điện, cắm thử 3 củ sạc khác nhau vẫn chết im. Yêu cầu hoàn tiền ngay.',
      'Tai nghe bên trái bị rè và nhỏ hơn hẳn bên phải ngay ngày đầu mở hộp. Nhắn tin khiếu nại shop xem mà không rep!',
      'Hàng kém chất lượng hoàn toàn khác xa hình ảnh quảng cáo, cảm giác như hàng nhái. Đóng gói sơ sài cẩu thả.',
      'Giao thiếu cáp sạc đi kèm và phiếu bảo hành. Gọi hotline không ai nghe máy, dịch vụ hậu mãi quá tệ.'
    ],
    qa: [
      'Shop ơi sản phẩm này có tương thích với iPhone 15 và laptop Windows không ạ? Bảo hành bao lâu vậy shop?',
      'Cho mình hỏi cách reset kết nối Bluetooth khi đổi sang máy khác với, mình làm theo tờ hướng dẫn chưa được.'
    ]
  },
  gaming: {
    pos: [
      'Bàn phím gõ cực kỳ êm, âm thanh creamy rất đã tai, LED RGB sáng đều và đẹp. Đáng tiền từng đồng!',
      'Chuột siêu nhẹ 58g cầm vẩy tâm FPS mượt không có độ trễ, cảm biến nhạy, pin trâu dùng cả tuần không lo hết.',
      'Đóng gói bọc xốp chống sốc cực cẩn thận, hộp nguyên vẹn không móp tí nào. Giao hàng nhanh như chớp.',
      'Build chắc chắn, keycap PBT không bị bóng dầu, kết nối cả 3 mode Bluetooth/2.4G/dây đều ổn định.',
      'Shop hỗ trợ cài phần mềm chỉnh macro rất nhiệt tình, tư vấn đúng switch mình thích. Sẽ ủng hộ dài lâu!'
    ],
    mild: [
      'Phím gõ ngon, ổn định, nhưng phần mềm tùy chỉnh LED hơi khó dùng lúc đầu. Giao hàng hơi lâu 1 chút.',
      'Chuột cầm ôm tay, mắt đọc chính xác, nhưng feet chuột hơi mỏng. Đóng gói ổn, shipper thân thiện.',
      'Lót chuột in sắc nét, đường khâu viền chắc chắn, mới mở hơi có mùi cao su nhẹ nhưng phơi 1 ngày là hết.'
    ],
    neu: [
      'Dùng tạm ổn trong phân khúc giá rẻ, switch hơi kêu hơn mình nghĩ nhưng vẫn gõ văn phòng bình thường.',
      'Thiết kế đẹp nhưng vỏ nhựa cảm giác hơi rỗng, pin dùng bật full LED tụt khá nhanh, tắt LED thì ổn.',
      'Giao hàng đúng hẹn, hàng giống mô tả cơ bản nhưng không được xịn như trên video review lắm.'
    ],
    neg2: [
      'Phím Space bị lọc xọc hơi khó chịu, dây cáp đi kèm lỏng lẻo. Nhắn shop hỏi bảo hành phản hồi khá chậm.',
      'Chuột bị double click nhẹ ở nút trái sau 1 tuần sử dụng, hộp móp méo do đóng gói không kỹ.',
      'Đặt switch đỏ mà shop giao nhầm switch xanh gõ ồn quá trời, làm phiền người xung quanh.'
    ],
    neg1: [
      'Cực kỳ bực mình! Nhận bàn phím về liệt luôn 3 phím E, R, T. Nhắn tin đổi trả shop đổ lỗi do vận chuyển.',
      'Chế độ không dây 2.4G bị lag giật liên tục không chơi game nổi, cắm dây cũng chập chờn. Hàng lỗi!',
      'Giao thiếu đầu thu USB receiver thì dùng không dây kiểu gì hả shop? CSKH làm ăn thiếu trách nhiệm quá.'
    ],
    qa: [
      'Shop ơi gửi giúp mình link tải driver chỉnh LED và DPI của mẫu này với ạ, mình tìm trên web không thấy.',
      'Bàn phím này có hỗ trợ hot-swap 5 pin và dùng được cho MacBook không shop ơi?'
    ]
  },
  beauty: {
    pos: [
      'Serum thấm cực nhanh không bị bết dính, dùng 2 tuần thấy da dịu đỏ và căng bóng rõ rệt. Hàng chuẩn chính hãng!',
      'Kem chống nắng nâng tông tự nhiên không bị vệt trắng, kiềm dầu ổn suốt 6 tiếng. Mua đúng đợt sale được tặng thêm sample.',
      'Sữa rửa mặt dịu nhẹ, rửa xong da mềm mịn không bị khô căng. Đóng gói có seal niêm phong kỹ càng, date xa 2028.',
      'Màu son đỏ đất tôn da cực kỳ, chất son mềm mịn không lộ vân môi. Giao hàng nhanh, shipper dễ thương.',
      'Check mã vạch đầy đủ, hàng mall uy tín nên rất yên tâm khi dùng lên mặt. Shop tư vấn chọn tông màu siêu có tâm.'
    ],
    mild: [
      'Chất kem mướt, dễ tán, mùi thơm dịu nhẹ nhưng kiềm dầu vùng chữ T khoảng 4 tiếng là hơi bóng nhẹ.',
      'Sản phẩm dùng rất ưng ý, tuy nhiên giao hàng hơi lâu mất 5 ngày mới tới, hộp giấy ngoài hơi bị móp.',
      'Màu son ngoài đời hơi trầm hơn ảnh mẫu 1 xíu nhưng đánh lên vẫn xinh, đóng gói cẩn thận.'
    ],
    neu: [
      'Mới dùng thử vài ngày thấy dịu nhẹ không kích ứng, còn hiệu quả dưỡng sáng chắc phải kiên trì thêm mới thấy.',
      'Sữa rửa mặt tạo bọt vừa phải, dùng ổn nhưng không quá khác biệt so với loại cũ mình hay dùng.',
      'Giá hợp lý, giao đúng hàng, hạn sử dụng còn hơn 1 năm. Chất lượng ở mức ổn áp.'
    ],
    neg2: [
      'Đóng gói không kỹ làm nắp chai bị rò rỉ một ít serum ra ngoài hộp. Rất tiếc vì sản phẩm dùng cũng tạm được.',
      'Chất kem hơi đặc và bí da với người da dầu như mình, đánh lên hơi bị vón cục nhẹ.',
      'Nhắn hỏi shop tư vấn cho da nhạy cảm mà đợi cả ngày không thấy trả lời, giao hàng cũng khá chậm.'
    ],
    neg1: [
      'Quá sợ hãi! Dùng xong bị nổi mẩn đỏ và ngứa rát khắp má dù shop cam kết dịu nhẹ cho da nhạy cảm.',
      'Nghi ngờ hàng không chuẩn vì mùi cồn nồng nặc và bao bì in chữ nhòe khác hẳn chai mình mua ở store trước đó.',
      'Giao hàng cận date chỉ còn 2 tháng nữa hết hạn mà không hề báo trước trong mô tả! Yêu cầu trả hàng hoàn tiền.'
    ],
    qa: [
      'Shop ơi da mình đang treatment bằng retinol thì có dùng chung serum B5 này sáng tối được không ạ?',
      'Cho hỏi bầu bí tháng thứ 5 có sử dụng được kem chống nắng này không shop?'
    ]
  },
  fashion: {
    pos: [
      'Vải dày dặn mát tay, đường may tỉ mỉ không hề có chỉ thừa, lên form đứng dáng cực đẹp luôn!',
      'Mặc vừa in theo bảng size shop tư vấn, màu bên ngoài còn đẹp hơn trong ảnh. Giao hàng nhanh, có mùi thơm dễ chịu.',
      'Áo khoác chống gió chống mưa nhẹ rất tốt, khóa kéo trơn tru, túi trong sâu đựng điện thoại tiện lợi.',
      'Mua lần thứ 3 ở shop rồi chưa bao giờ thất vọng, săn live TikTok được voucher giảm sâu quá hời!',
      'Giày đi cực êm chân, đế tôn dáng mà vẫn nhẹ tênh, đi bộ cả ngày không bị đau gót.'
    ],
    mild: [
      'Áo đẹp, vải mềm mát, nhưng form hơi rộng hơn bảng size một chút. Bạn nào thích mặc vừa nên lùi 1 size nhé.',
      'Chất lượng sản phẩm xứng đáng 5 sao nhưng shipper giao hàng hơi chậm và thái độ hơi cộc lốc.',
      'Màu thực tế hơi nhạt hơn ảnh chụp studio một tông, nhưng chất vải mặc rất thích, đóng gói lịch sự.'
    ],
    neu: [
      'Áo mặc tạm ổn so với mức giá bình dân, vải hơi mỏng một chút nhưng mặc mùa hè cũng mát.',
      'Đường may bình thường, có vài sợi chỉ thừa tự cắt đi là ổn. Giao hàng đúng hẹn.',
      'Túi kiểu dáng xinh nhưng dây đeo hơi cứng, dùng đi chơi chụp ảnh thì hợp lý.'
    ],
    neg2: [
      'Đặt size M màu đen mà shop gửi nhầm size L màu xám. Nhắn tin xin đổi hàng chờ 2 ngày chưa thấy phản hồi.',
      'Vải bị xù lông và ra màu ngay lần giặt đầu tiên dù mình giặt tay bằng nước lạnh. Hơi thất vọng.',
      'Khóa kéo hơi rít và có vết bẩn nhỏ ở gấu áo, shop kiểm hàng trước khi gửi chưa kỹ.'
    ],
    neg1: [
      'Hàng hoàn toàn không giống ảnh livestream! Vải thô cứng, đường may xô lệch bung chỉ tùm lum, không mặc nổi.',
      'Giao sai mẫu hoàn toàn mà nhắn tin khiếu nại shop trả lời cộc lốc, không chịu hỗ trợ phí ship đổi trả!',
      'Giày bị bong keo hở mũi ngay ngày đầu đi, mùi keo nồng nặc. Phí tiền, không bao giờ quay lại shop này.'
    ],
    qa: [
      'Shop ơi mình cao 1m65 nặng 58kg thì mặc size M hay L để lên form rộng thoải mái ạ?',
      'Mẫu này còn hàng màu kem size S không shop, mình đặt thêm 1 cái nữa.'
    ]
  },
  appliance: {
    pos: [
      'Nồi chiên không dầu hoạt động êm ru, thức ăn chín đều giòn rụm, cửa kính trong suốt dễ quan sát cực tiện!',
      'Máy hút bụi lực hút mạnh bất ngờ, hút sạch lông mèo và bụi mịn trên sofa, tháo lắp vệ sinh rất dễ dàng.',
      'Máy lọc không khí chạy chế độ ngủ siêu êm không nghe tiếng động, cảm biến bụi nhạy, phòng thoáng hẳn.',
      'Hàng chính hãng nguyên thùng, đóng gói 2 lớp carton chắc chắn. Giao hàng hỏa tốc trong ngày rất chuyên nghiệp.',
      'Ấm đun sôi siêu nhanh, vỏ 2 lớp cách nhiệt an toàn cho nhà có trẻ nhỏ. Rất đáng mua!'
    ],
    mild: [
      'Máy chạy tốt, đúng công suất mô tả, nhưng dây nguồn hơi ngắn phải dùng thêm ổ cắm nối. Tổng thể vẫn rất ưng.',
      'Nồi chiên nướng đồ ngon, dễ rửa, chỉ có điều lần đầu nướng hơi có mùi nhựa mới, rửa kỹ chạy không tải 10 phút là hết.',
      'Sản phẩm chất lượng tốt, bảo hành điện tử tiện lợi, nhưng đơn vị vận chuyển giao trễ 2 ngày.'
    ],
    neu: [
      'Dùng ổn trong tầm giá gia đình nhỏ, tiếng ồn khi bật mức max hơi to một chút nhưng chấp nhận được.',
      'Hàng giao đúng mẫu, thiết kế gọn đẹp nhưng dung tích thực tế cảm giác hơi nhỏ hơn hình dung.',
      'Chức năng cơ bản hoạt động bình thường, cần dùng vài tháng nữa mới đánh giá được độ bền động cơ.'
    ],
    neg2: [
      'Pin máy hút bụi bật chế độ mạnh chỉ trụ được hơn 10 phút là hết, hơi bất tiện khi dọn nhà rộng.',
      'Thùng hàng bị móp nặng góc dưới, vỏ máy có vết cấn nhẹ. Đóng gói đồ điện tử như vậy là quá chủ quan.',
      'Nhắn hỏi shop cách kích hoạt bảo hành điện tử nhưng CSKH phản hồi chậm và hướng dẫn không rõ ràng.'
    ],
    neg1: [
      'Nhận nồi chiên về cắm điện không lên nguồn, màn hình cảm ứng liệt hoàn toàn! Rất mất công đóng gói gửi trả.',
      'Lớp chống dính lòng nồi bong tróc ngay sau 2 lần sử dụng dù mình chỉ rửa bằng mút mềm. Chất lượng quá tệ!',
      'Máy kêu to bất thường và có mùi khét sau 5 phút chạy, gọi bảo hành đùn đẩy trách nhiệm. Quá thất vọng!'
    ],
    qa: [
      'Shop ơi màng lọc HEPA thay thế của máy này sau 6 tháng có bán lẻ trên gian hàng không ạ?',
      'Cho mình hỏi cách kích hoạt bảo hành chính hãng 24 tháng bằng số serial ở đáy máy với.'
    ]
  },
  home: {
    pos: [
      'Bình giữ nhiệt xịn thật sự, bỏ đá từ sáng tới tối vẫn còn nguyên viên, không bị đọng nước bên ngoài vỏ.',
      'Đèn bàn học ánh sáng dịu mắt không nhấp nháy, chuyển 3 chế độ màu cảm ứng rất nhạy, thiết kế tối giản đẹp.',
      'Quạt mini gió mát mạnh bất ngờ, pin 5000mAh mang đi làm cả ngày không lo hết, gấp gọn bỏ túi tiện lắm.',
      'Hộp cơm inox 304 dày dặn, gioăng cao su kín mít không hề bị rò canh, tặng kèm túi giữ nhiệt rất xinh.'
    ],
    mild: [
      'Bình đẹp, giữ nhiệt lâu, nhưng ống hút hơi cứng một xíu. Giao hàng nhanh, đóng gói cẩn thận.',
      'Đèn sáng tốt, cần đèn linh hoạt, tuy nhiên phần chân đế hơi nhẹ nếu kéo ngả quá mức. Vẫn cho 4 sao.'
    ],
    neu: [
      'Quạt mát ở mức số 3 nhưng hơi kêu vù vù, để số 1-2 thì êm. Giá rẻ nên chất lượng thế là hợp lý.',
      'Hộp cơm giữ ấm khoảng 3-4 tiếng là nguội dần, phù hợp mang đi làm có lò vi sóng quay lại.'
    ],
    neg2: [
      'Nắp bình vặn hơi bị kênh, nghiêng bình là rỉ nước ra balo. Đóng gói chỉ quấn 1 lớp chống sốc mỏng.',
      'Giao sai màu xanh thay vì màu be mình chọn, nhắn tin shop xin đổi mà rep chậm quá.'
    ],
    neg1: [
      'Bình giữ nhiệt bị mất chân không, đổ nước nóng vào là vỏ ngoài nóng bỏng tay không giữ nhiệt được 1 tiếng!',
      'Đèn học nhận về bị nứt chân đế và chập chờn lúc sáng lúc tắt. Yêu cầu hoàn hàng hoàn tiền ngay.'
    ],
    qa: [
      'Bình giữ nhiệt 900ml này có vừa hộc để ly trên ô tô không shop ơi?',
      'Hộp cơm inox này có bỏ vào lò vi sóng hâm nóng trực tiếp được không ạ?'
    ]
  },
  books: {
    pos: [
      'Sách in giấy đẹp, chữ sắc nét, bọc màng co mới tinh và đóng gói kèm bìa cứng chống quăn góc siêu có tâm!',
      'Balo đựng vừa laptop 15.6 inch thoải mái, ngăn chống sốc dày dặn, đeo lên vai rất êm không bị đau lưng.',
      'Giấy sổ dày 100gsm viết bút mực không hề bị lem sang trang sau, màu giấy kem dễ chịu cho mắt.',
      'Tiki giao siêu nhanh trong 2 tiếng, sách chuẩn nhà xuất bản, nội dung cực kỳ hữu ích và dễ áp dụng.'
    ],
    mild: [
      'Nội dung sách hay, in đẹp nhưng gáy sách bị cấn nhẹ một vết nhỏ trong quá trình vận chuyển.',
      'Balo nhiều ngăn tiện lợi, vải chống thấm nhẹ ổn, nhưng cổng sạc USB gắn bên hông hơi lỏng nhẹ.'
    ],
    neu: [
      'Sổ tay đẹp nhưng kích thước hơi nhỏ hơn mình nghĩ, bút viết trơn bình thường. Đóng gói ổn.',
      'Balo dùng đi học đi làm tạm ổn trong tầm giá, đường chỉ ở quai xách nhìn chưa quá dày dặn.'
    ],
    neg2: [
      'Đóng gói sách không có túi chống sốc nên 4 góc bìa cứng bị dập hết, nhìn rất xót luôn shop ơi.',
      'Trong hộp 12 cây bút có 3 cây bị tắc mực viết không ra nét. Mong shop kiểm tra kỹ hơn.'
    ],
    neg1: [
      'Sách bị in lỗi thiếu hẳn 16 trang giữa chương 4 và rách bìa sau! Quá thất vọng với khâu kiểm hàng.',
      'Balo mới đeo đi làm được 3 ngày đã đứt bung đường may quai đeo, nhắn shop bảo hành không ai trả lời.'
    ],
    qa: [
      'Shop ơi cuốn này là bản tái bản mới nhất năm 2026 có kèm ebook phụ lục không ạ?',
      'Balo này có ngăn riêng chống sốc cho MacBook Pro 16 inch không shop?'
    ]
  },
  health: {
    pos: [
      'Whey vị socola cực dễ uống không bị ngọt gắt, pha tan nhanh không vón cục. Tem nhập khẩu chính hãng đầy đủ!',
      'Thảm tập yoga dày 8mm êm gối, độ bám sàn tốt không bị trơn trượt khi đổ mồ hôi, không có mùi nhựa hắc.',
      'Viên Omega-3 dễ nuốt không bị tanh ợ hơi, date mới tận 2028. Giao hàng nhanh, đóng gói chắc chắn.',
      'Bình lắc nhựa Tritan dày đẹp, nắp bật chắc chắn không rỉ nước khi lắc mạnh, vệ sinh rất dễ.'
    ],
    mild: [
      'Thảm tập êm, màu đẹp nhưng hơi to và nặng một chút khi mang đi phòng tập. Giao hàng đúng hẹn.',
      'Whey uống ổn, tiêu hóa tốt không bị đầy bụng, nhưng giá đợt này hơi tăng nhẹ so với tháng trước.'
    ],
    neu: [
      'Dầu cá mới uống được 1 tuần nên chưa rõ hiệu quả, đóng gói bình thường, giao hàng đúng thời gian.',
      'Bình lắc dùng tạm được nhưng vạch chia ml in hơi mờ, rửa nhiều sợ dễ tróc.'
    ],
    neg2: [
      'Hộp whey bị móp nặng và rách nhẹ seal nắp ngoài do vận chuyển quăng quật, may bên trong chưa bị đổ.',
      'Thảm yoga bị rách một vết nhỏ ở mép và giao chậm hơn dự kiến 3 ngày.'
    ],
    neg1: [
      'Bình lắc rỉ nước tùm lum ở ren nắp dù đã vặn hết cỡ, ướt hết cả túi đồ tập! Quá tệ.',
      'Nhận hộp thực phẩm chức năng bị vỡ nắp, viên nang dính bết vào nhau như bị bảo quản nơi ẩm nóng. Yêu cầu hoàn tiền!'
    ],
    qa: [
      'Shop ơi sản phẩm Whey này có chứa lactose không ạ, mình hơi nhạy cảm với sữa bò?',
      'Viên Omega-3 này mỗi ngày uống mấy viên và uống trước hay sau ăn thì tốt nhất ạ?'
    ]
  },
  baby: {
    pos: [
      'Tã quần siêu mỏng nhẹ mà thấm hút đỉnh thật sự, bé nhà mình mặc xuyên đêm 10 tiếng không hề bị tràn hay hăm!',
      'Bình sữa PPSU chịu nhiệt tốt, núm ti mềm như ti mẹ nên bé hợp tác bú ngay từ lần đầu. Hàng chuẩn chính hãng.',
      'Bộ xếp hình gỗ mài nhẵn mịn không dằm xước, màu sơn an toàn, bé 3 tuổi mê mẩn chơi cả buổi quên xem tivi.',
      'Khăn ướt không mùi mềm mịn, giấy dai không bị xơ bông, mua combo 6 gói giá siêu tiết kiệm. Giao hàng nhanh!'
    ],
    mild: [
      'Tã thấm tốt, lưng thun mềm không hằn bụng bé, nhưng form tã hơi nhỏ nhẹ so với các hãng khác nên mẹ tăng 1 size nhé.',
      'Đồ chơi gỗ đẹp, bé thích lắm nhưng hộp đựng giấy hơi mỏng bị rách góc khi shipper giao tới.'
    ],
    neu: [
      'Khăn ướt dùng tạm ổn, độ ẩm vừa phải nhưng rút hay bị dính liền 2-3 tờ một lúc.',
      'Bình sữa chất lượng ổn, giao đúng màu nhưng không có hộp giấy riêng mà chỉ bọc túi nilon.'
    ],
    neg2: [
      'Đặt tã size L mà shop giao nhầm size M làm bé mặc bị chật bụng! Đợi shop phản hồi đổi hàng lâu quá.',
      'Bộ xếp hình gỗ bị thiếu mất 4 khối hình và một vài miếng sơn hơi bị lem màu.'
    ],
    neg1: [
      'Bình sữa bị nứt cổ bình và núm ti có mùi nhựa rất khó chịu, đồ cho trẻ sơ sinh mà làm ăn cẩu thả quá!',
      'Tã bị tràn ngược ra ngoài chỉ sau 2 tiếng làm ướt hết nệm, bé mặc bị đỏ hăm da. Không dám dùng tiếp!'
    ],
    qa: [
      'Bé nhà mình 11kg bụng hơi tròn thì mặc tã quần size L hay XL cho thoải mái vậy shop?',
      'Bình sữa này có dùng chung được với núm ti Pigeon cổ rộng không ạ?'
    ]
  }
};

const spamComments = [
  'Nhận xu thôi nha mọi người, hình ảnh và video chỉ mang tính chất nhận xu hihi',
  'Ok ok ok ok ok giao hang nhanh nhan xu',
  'Chưa dùng thử nhưng cứ đánh giá 5 sao lấy xu trước đã ạ',
  'Sản phẩm đẹp lắm ạ (đánh giá mang tính chất nhận xu shopee)'
];

const extraClosingPhrasesPos = [
  '',
  ' Chắc chắn sẽ quay lại ủng hộ shop!',
  ' Đáng đồng tiền bát gạo, khuyên mọi người nên mua.',
  ' Cho shop 10 điểm dịch vụ luôn ạ!',
  ' Rất ưng ý, sẽ giới thiệu cho bạn bè.'
];

const extraClosingPhrasesNeg = [
  '',
  ' Mong shop xem lại cách làm việc và khâu đóng gói.',
  ' Thực sự quá mất thời gian với đơn hàng này.',
  ' Rất thất vọng về trải nghiệm mua sắm lần này.'
];

// Build SQL
const lines = [];
lines.push('SET NOCOUNT ON;');
lines.push('SET XACT_ABORT ON;');
lines.push('GO');

const now = new Date();
const iso = (d) => d.toISOString();

// 1. Insert 9 new stores (idempotent check by StoreCodeOnPlatform)
const storeMeta = [];
for (let sIdx = 0; sIdx < stores.length; sIdx++) {
  const s = stores[sIdx];
  const storeId = s.existing ? s.id : makeGuid(`STORE_${s.code}`);
  const storeCreated = new Date(now.getTime() - (60 - sIdx * 3) * 86400_000);
  const lastSynced = new Date(now.getTime() - randInt(5, 180) * 60_000);

  if (!s.existing) {
    lines.push(`
IF NOT EXISTS (SELECT 1 FROM coresync.StoreConnections WHERE Id = '${storeId}')
BEGIN
    INSERT INTO coresync.StoreConnections (Id, PlatformId, StoreName, StoreCodeOnPlatform, Status, LastSyncedAt, CreatedAt, TenantId)
    VALUES ('${storeId}', ${s.platformId}, ${sqlStr(s.name)}, ${sqlStr(s.code)}, 'CONNECTED', '${iso(lastSynced)}', '${iso(storeCreated)}', '${TENANT_ID}');
END`);
  } else {
    lines.push(`UPDATE coresync.StoreConnections SET LastSyncedAt = '${iso(lastSynced)}' WHERE Id = '${storeId}';`);
  }

  // 2. Products (4 per shop = 40 total)
  const productMeta = [];
  for (let pIdx = 0; pIdx < s.products.length; pIdx++) {
    const p = s.products[pIdx];
    const prodId = p.existing ? p.id : makeGuid(`PROD_${s.code}_${p.sku}`);
    const prodCreated = new Date(now.getTime() - (45 - pIdx * 2) * 86400_000);
    const imgUrl = PRODUCT_IMAGES[p.sku] || null;
    if (!p.existing) {
      lines.push(`
IF NOT EXISTS (SELECT 1 FROM coresync.Products WHERE Id = '${prodId}')
BEGIN
    INSERT INTO coresync.Products (Id, StoreId, PlatformProductId, Sku, Name, ImageUrl, CategoryName, CreatedAt, TenantId)
    VALUES ('${prodId}', '${storeId}', ${sqlStr(`PID_${s.code}_${pIdx + 1}`)}, ${sqlStr(p.sku)}, ${sqlStr(p.name)}, ${sqlStr(imgUrl)}, ${sqlStr(p.category)}, '${iso(prodCreated)}', '${TENANT_ID}');
END`);
    } else if (imgUrl) {
      lines.push(`UPDATE coresync.Products SET ImageUrl = ${sqlStr(imgUrl)} WHERE Id = '${prodId}' AND (ImageUrl IS NULL OR LEN(ImageUrl) = 0);`);
    }
    productMeta.push({ ...p, id: prodId });
  }

  // 3. Customers (8 per shop = 80 total)
  const customerMeta = [];
  for (let cIdx = 0; cIdx < 8; cIdx++) {
    const custId = makeGuid(`CUST_${s.code}_${cIdx + 1}`);
    const useHandle = cIdx % 4 === 3;
    const displayName = useHandle
      ? `${pick(handles)}_${sIdx + 1}${cIdx}`
      : `${pick(firstNames)} ${pick(middleNames)} ${pick(lastNames)}`;
    const r = rand();
    let riskLevel = 'NORMAL';
    if (r < 0.18) riskLevel = 'VIP';
    else if (r < 0.25) riskLevel = 'HIGH';
    else if (r < 0.30) riskLevel = 'POTENTIAL_BOMMER';

    const custCreated = new Date(now.getTime() - randInt(10, 50) * 86400_000);
    lines.push(`
IF NOT EXISTS (SELECT 1 FROM coresync.Customers WHERE Id = '${custId}')
BEGIN
    INSERT INTO coresync.Customers (Id, StoreId, PlatformUserId, DisplayName, TotalReviewsCount, RiskLevel, CreatedAt, TenantId)
    VALUES ('${custId}', '${storeId}', ${sqlStr(`USR_${s.code}_${cIdx + 1}`)}, ${sqlStr(displayName)}, 1, '${riskLevel}', '${iso(custCreated)}', '${TENANT_ID}');
END`);
    customerMeta.push({ id: custId, displayName, riskLevel });
  }

  storeMeta.push({ ...s, id: storeId, products: productMeta, customers: customerMeta });
}

// 4. Response Templates & Automation Rules across shops
const templates = [
  {
    id: makeGuid('TPL_POS_5'),
    storeId: null,
    title: 'Cảm ơn đánh giá 5 sao tích cực (Toàn hệ thống)',
    rating: 5,
    sentiment: 'POS',
    aspect: null,
    content: 'Dạ {{store_name}} chân thành cảm ơn {{customer_name}} đã tin tưởng lựa chọn {{product_name}} và dành tặng đánh giá 5 sao! Chúc bạn có trải nghiệm thật tuyệt vời và hẹn gặp lại trong những đơn hàng tiếp theo ạ.'
  },
  {
    id: makeGuid('TPL_POS_4'),
    storeId: null,
    title: 'Cảm ơn 4 sao & ghi nhận góp ý giao hàng',
    rating: 4,
    sentiment: 'POS',
    aspect: 'SHIPPING',
    content: 'Cảm ơn {{customer_name}} đã đánh giá cho {{product_name}}. Shop rất tiếc nếu trải nghiệm vận chuyển chưa thật sự trọn vẹn và sẽ làm việc lại với đơn vị giao hàng để phục vụ bạn tốt hơn lần sau ạ!'
  },
  {
    id: makeGuid('TPL_NEU_3'),
    storeId: null,
    title: 'Phản hồi đánh giá trung tính 3 sao',
    rating: 3,
    sentiment: 'NEU',
    aspect: null,
    content: 'Chào {{customer_name}}, cảm ơn bạn đã chia sẻ góp ý thực tế về {{product_name}}. Nếu cần hỗ trợ hướng dẫn sử dụng hoặc tư vấn thêm, bạn cứ nhắn tin trực tiếp cho {{store_name}} nhé!'
  },
  {
    id: makeGuid('TPL_NEG_12'),
    storeId: null,
    title: 'Xin lỗi khẩn cấp & hỗ trợ đổi trả (1-2 sao)',
    rating: 1,
    sentiment: 'NEG',
    aspect: 'PRODUCT',
    content: 'Chào {{customer_name}}, {{store_name}} thành thật xin lỗi vì trải nghiệm chưa tốt với {{product_name}}. Bộ phận CSKH đã tiếp nhận phản ánh và sẽ liên hệ hỗ trợ đổi mới/hoàn tiền cho bạn trong vòng 2 giờ tới ạ!'
  },
  {
    id: makeGuid('TPL_QA'),
    storeId: null,
    title: 'Hỗ trợ câu hỏi tư vấn / bảo hành',
    rating: null,
    sentiment: 'NEU',
    aspect: 'SERVICE',
    content: 'Chào {{customer_name}}, cảm ơn bạn đã quan tâm đến {{product_name}}. Nhân viên tư vấn của {{store_name}} đã gửi thông tin chi tiết vào mục chat, bạn kiểm tra giúp shop nhé!'
  }
];

for (const t of templates) {
  lines.push(`
IF NOT EXISTS (SELECT 1 FROM engagement.ResponseTemplates WHERE Id = '${t.id}')
BEGIN
    INSERT INTO engagement.ResponseTemplates (Id, StoreId, Title, TargetRating, TargetSentiment, TargetAspect, ContentTemplate, IsActive, CreatedByUserId, CreatedAt, TenantId)
    VALUES ('${t.id}', ${t.storeId ? `'${t.storeId}'` : 'NULL'}, ${sqlStr(t.title)}, ${t.rating ?? 'NULL'}, ${sqlStr(t.sentiment)}, ${sqlStr(t.aspect)}, ${sqlStr(t.content)}, 1, '${ADMIN_USER_ID}', '${iso(now)}', '${TENANT_ID}');
END`);
}

const rules = [
  {
    id: makeGuid('RULE_NEG_TICKET'),
    storeId: null,
    name: 'Tự động tạo Ticket khẩn cấp & cảnh báo cho đánh giá 1-2 sao',
    minR: 1,
    maxR: 2,
    sentiments: '["NEG"]',
    action: 'DRAFT_FOR_APPROVAL',
    delay: 0,
    templateId: templates[3].id,
    useAi: 1,
    autoTicket: 1
  },
  {
    id: makeGuid('RULE_POS_AUTO'),
    storeId: null,
    name: 'Tự động cảm ơn đánh giá 5 sao trên toàn bộ gian hàng',
    minR: 5,
    maxR: 5,
    sentiments: '["POS"]',
    action: 'AUTO_REPLY_IMMEDIATELY',
    delay: 0,
    templateId: templates[0].id,
    useAi: 0,
    autoTicket: 0
  },
  {
    id: makeGuid('RULE_MID_DRAFT'),
    storeId: null,
    name: 'Tạo bản nháp AI cho đánh giá 3-4 sao để CSKH duyệt',
    minR: 3,
    maxR: 4,
    sentiments: '["NEU","POS","MIXED"]',
    action: 'DRAFT_FOR_APPROVAL',
    delay: 15,
    templateId: templates[2].id,
    useAi: 1,
    autoTicket: 0
  }
];

for (const r of rules) {
  lines.push(`
IF NOT EXISTS (SELECT 1 FROM engagement.AutomationRules WHERE Id = '${r.id}')
BEGIN
    INSERT INTO engagement.AutomationRules (Id, StoreId, RuleName, MinRating, MaxRating, ApplySentimentsJson, ActionType, DelayMinutes, SelectedTemplateId, UseAiGenerative, AutoCreateTicket, IsEnabled, CreatedAt, TenantId)
    VALUES ('${r.id}', ${r.storeId ? `'${r.storeId}'` : 'NULL'}, ${sqlStr(r.name)}, ${r.minR}, ${r.maxR}, ${sqlStr(r.sentiments)}, '${r.action}', ${r.delay}, '${r.templateId}', ${r.useAi}, ${r.autoTicket}, 1, '${iso(now)}', '${TENANT_ID}');
END`);
}

// 5. Generate 360 diverse reviews (36 per shop, 9 per product) across last 30 days + Outbox events!
let totalReviews = 0;
const REVIEW_PER_PRODUCT = 9; // 40 products * 9 = 360 reviews!

for (let sIdx = 0; sIdx < storeMeta.length; sIdx++) {
  const s = storeMeta[sIdx];
  const pool = domainReviews[s.domain];

  for (let pIdx = 0; pIdx < s.products.length; pIdx++) {
    const p = s.products[pIdx];

    for (let rIdx = 0; rIdx < REVIEW_PER_PRODUCT; rIdx++) {
      totalReviews++;
      const reviewId = makeGuid(`REV_${s.code}_${p.sku}_${rIdx + 1}`);
      const eventId = makeGuid(`EVT_REV_${s.code}_${p.sku}_${rIdx + 1}`);
      const outboxId = makeGuid(`OUTBOX_${s.code}_${p.sku}_${rIdx + 1}`);

      // Pick sentiment/rating bucket with realistic e-commerce distribution
      const roll = rand();
      let rating = 5;
      let comment = '';
      if (roll < 0.025) {
        // Spam
        rating = pick([5, 5, 4]);
        comment = pick(spamComments);
      } else if (roll < 0.075) {
        // Q&A intent
        rating = pick([5, 4, 3]);
        comment = pick(pool.qa);
      } else if (roll < 0.51) {
        // 5-star positive
        rating = 5;
        comment = pick(pool.pos) + pick(extraClosingPhrasesPos);
      } else if (roll < 0.68) {
        // 4-star mild positive/mixed
        rating = 4;
        comment = pick(pool.mild);
      } else if (roll < 0.80) {
        // 3-star neutral/mixed
        rating = 3;
        comment = pick(pool.neu);
      } else if (roll < 0.90) {
        // 2-star negative
        rating = 2;
        comment = pick(pool.neg2) + pick(extraClosingPhrasesNeg);
      } else {
        // 1-star strong negative
        rating = 1;
        comment = pick(pool.neg1) + pick(extraClosingPhrasesNeg);
      }

      // Bias customer selection: HIGH/POTENTIAL_BOMMER slightly more likely to leave low ratings, VIP more likely to buy frequently
      let cust = pick(s.customers);
      if (rating <= 2 && rand() < 0.4) {
        const risky = s.customers.filter((c) => c.riskLevel === 'HIGH' || c.riskLevel === 'POTENTIAL_BOMMER');
        if (risky.length > 0) cust = pick(risky);
      } else if (rating === 5 && rand() < 0.35) {
        const vips = s.customers.filter((c) => c.riskLevel === 'VIP');
        if (vips.length > 0) cust = pick(vips);
      }

      // Timestamp across last 30 days (with 12% today, 28% last 7 days, 60% 8-29 days ago)
      const timeRoll = rand();
      let offsetMinutes;
      if (timeRoll < 0.12) {
        offsetMinutes = randInt(10, 6 * 60); // today
      } else if (timeRoll < 0.40) {
        offsetMinutes = randInt(1 * 1440, 7 * 1440); // last 1-7 days
      } else {
        offsetMinutes = randInt(7 * 1440, 29 * 1440); // 7-29 days ago
      }
      const reviewDate = new Date(now.getTime() - offsetMinutes * 60_000);
      const status = rating === 5 && rand() < 0.55 ? 'REPLIED' : 'PENDING';
      const platRevId = `SEED_${s.platformCode}_${sIdx + 1}_${pIdx + 1}_${String(rIdx + 1).padStart(3, '0')}`;
      const orderId = `ORD_${s.platformCode.slice(0, 3)}_${20261100 + randInt(1, 40)}_${String(totalReviews).padStart(4, '0')}`;

      const payload = JSON.stringify({
        ReviewId: reviewId,
        StoreId: s.id,
        Rating: rating,
        ReviewText: comment,
        ReviewCreatedAt: iso(reviewDate),
        EventId: eventId,
        OccurredOnUtc: iso(now),
        TenantId: TENANT_ID,
        CustomerName: cust.displayName,
        ProductName: p.name,
        StoreName: s.name
      });

      lines.push(`
IF NOT EXISTS (SELECT 1 FROM coresync.Reviews WHERE Id = '${reviewId}')
BEGIN
    INSERT INTO coresync.Reviews (Id, StoreId, ProductId, CustomerId, PlatformReviewId, OrderIdOnPlatform, Rating, CommentText, ReviewCreatedAt, SyncedAt, Status, CreatedAt, TenantId)
    VALUES ('${reviewId}', '${s.id}', '${p.id}', '${cust.id}', '${platRevId}', '${orderId}', ${rating}, ${sqlStr(comment)}, '${iso(reviewDate)}', '${iso(now)}', '${status}', '${iso(reviewDate)}', '${TENANT_ID}');

    INSERT INTO messaging.OutboxMessages (Id, EventId, TenantId, EventType, PayloadJson, OccurredOnUtc, RetryCount, IsDeadLettered)
    VALUES ('${outboxId}', '${eventId}', '${TENANT_ID}', 'HigenAbsa.SharedKernel.Events.ReviewCreatedIntegrationEvent', ${sqlStr(payload)}, '${iso(now)}', 0, 0);
END`);
    }
  }
}

lines.push('GO');
lines.push(`
-- Update accurate TotalReviewsCount per customer
UPDATE c
SET c.TotalReviewsCount = ISNULL(cnt.Total, 1)
FROM coresync.Customers c
LEFT JOIN (
    SELECT CustomerId, COUNT(*) AS Total
    FROM coresync.Reviews
    WHERE CustomerId IS NOT NULL
    GROUP BY CustomerId
) cnt ON cnt.CustomerId = c.Id;
GO
`);

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const outPath = path.resolve(process.argv[2] || path.join(__dirname, 'seed_multishop_dataset.sql'));
fs.writeFileSync(outPath, lines.join('\n'), 'utf8');
console.log(`Generated ${outPath}: ${storeMeta.length} stores, ${storeMeta.length * 4} products, ${storeMeta.length * 8} customers, ${totalReviews} reviews + outbox events.`);
