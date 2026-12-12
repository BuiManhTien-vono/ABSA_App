/**
 * Multi-Shop Realistic Dataset Seeder for HIGEN-ABSA
 * Generates an idempotent UTF-8 SQL seed file covering:
 * - 10 shops across 4 platforms (SHOPEE, LAZADA, TIKI, TIKTOK_SHOP)
 * - 40 products with verified product thumbnails (ImageUrl)
 * - 80 customers across risk tiers (NORMAL, VIP, HIGH, POTENTIAL_BOMMER)
 * - 360 organic Vietnamese e-commerce reviews (100% matched per SKU: POS/NEU/NEG/MIXED/QA/SPAM)
 *   + Outbox events for ViSoBERT-ABSA inference
 *
 * Usage:
 *   node backend-dotnet/database/seed_multishop_dataset.mjs [output.sql] [--reset-seeded-reviews]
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

// 100% Product-specific review pools keyed strictly by SKU so every review matches its exact product!
const productReviews = {
  // === SHOP 1: HIGEN Official Store ===
  'HIGEN-AIR-01': {
    pos: [
      'Tai nghe HIGEN AirPro chống ồn ANC quá đỉnh, đeo ra quán cafe ồn ào mà gần như yên tĩnh hẳn, bass ấm nghe nhạc cực phê!',
      'Kết nối Bluetooth 5.3 siêu nhanh, mở nắp hộp là tự bắt máy luôn. Đeo cả buổi 3 tiếng không bị đau tai, pin trâu đúng mô tả.',
      'Hàng chính hãng nguyên seal, mic đàm thoại rõ ràng không bị vọng. Đóng gói chống sốc rất cẩn thận, giao hàng hỏa tốc trong ngày.'
    ],
    mild: [
      'Chất âm tai nghe rất ổn trong tầm giá, chống ồn tốt, nhưng cảm ứng chạm bên tai đôi lúc hơi nhạy khi chỉnh lại nút tai.',
      'Tai nghe đẹp, gọn nhẹ, nghe nhạc hay. Chỉ tiếc hộp giấy ngoài bị móp nhẹ một góc do bên vận chuyển.'
    ],
    neu: [
      'Âm thanh ở mức trung bình khá, bass ổn nhưng chống ồn chưa triệt để bằng dòng cao cấp hơn. Tầm giá này dùng tạm ổn.',
      'Tai nghe dùng nghe họp online và xem video bình thường, pin tầm 4 tiếng là phải bỏ lại vào hộp sạc.'
    ],
    neg2: [
      'Tai nghe thỉnh thoảng bị rớt kết nối 1 bên khi đi xa điện thoại khoảng 3m, nhắn shop hỏi cách khắc phục mà chờ khá lâu mới rep.',
      'Pin tai nghe tụt hơi nhanh khi bật chống ồn, hộp sạc có vết trầy nhỏ ngay khi vừa bóc seal.'
    ],
    neg1: [
      'Quá thất vọng! Tai nghe bên trái bị rè và nhỏ hơn hẳn bên phải ngay ngày đầu mở hộp, nhắn shop đổi trả thì không phản hồi!',
      'Nhận tai nghe về cắm sạc hộp không vào điện, đèn báo không sáng. Hàng lỗi hoàn toàn, yêu cầu hoàn tiền ngay!'
    ],
    qa: [
      'Shop ơi tai nghe AirPro này có kết nối cùng lúc 2 thiết bị iPhone và laptop Windows không ạ?',
      'Cho mình hỏi cách reset tai nghe HIGEN AirPro về mặc định khi đổi sang máy khác với shop ơi.'
    ]
  },
  'HIGEN-PWR-20K': {
    pos: [
      'Sạc dự phòng MagSafe hút nam châm siêu chắc, sạc nhanh 22.5W lên pin vù vù mà máy chỉ hơi ấm nhẹ. Dung lượng 20000mAh đi du lịch quá yên tâm!',
      'Thiết kế vỏ nhám sang trọng, có màn hình LED báo phần trăm pin rõ ràng. Sạc đầy iPhone được gần 4 lần, hàng chuẩn chính hãng.',
      'Đóng gói chắc chắn có đầy đủ tem bảo hành, tặng kèm cáp ngắn tiện lợi. Giao hàng siêu nhanh, nhân viên tư vấn nhiệt tình.'
    ],
    mild: [
      'Sạc nhanh tốt, nam châm hít chặt nhưng cục 20000mAh cầm gắn sau lưng điện thoại hơi dày và nặng tay một chút.',
      'Sạc dự phòng dùng rất ổn, sạc dây cực nhanh, chỉ có sạc không dây MagSafe hơi lâu hơn cắm dây chút xíu.'
    ],
    neu: [
      'Dung lượng thực tế sạc được khoảng 3 lần đầy điện thoại, chấp nhận được so với hiệu suất chuyển đổi. Giao hàng đúng hẹn.',
      'Ngoại hình sạc dự phòng đẹp, cầm chắc tay nhưng bề mặt nhám hơi dễ bám mồ hôi vân tay.'
    ],
    neg2: [
      'Sạc không dây MagSafe khá nóng máy sau 20 phút, lực hút nam châm qua ốp lưng thường hơi yếu dễ trượt.',
      'Hộp sạc dự phòng bị móp méo vì đóng gói chỉ quấn 1 lớp chống sốc mỏng, thời gian giao hàng chậm hơn dự kiến.'
    ],
    neg1: [
      'Cắm sạc dự phòng qua đêm mà đèn không nháy, không vào chút pin nào! Cổng Type-C bị lỏng cắm cáp cứ chập chờn. Quá tệ!',
      'Quảng cáo 20000mAh mà sạc đầy 1 lần điện thoại đã tụt mất hơn nửa vạch pin, nghi dung lượng ảo! Yêu cầu hoàn hàng.'
    ],
    qa: [
      'Sạc dự phòng 20000mAh này có được mang lên máy bay hành lý xách tay không shop ơi?',
      'Shop cho hỏi củ sạc nhanh bao nhiêu W thì sạc đầy lại cục pin dự phòng này nhanh nhất ạ?'
    ]
  },
  'HIGEN-SPK-02': {
    pos: [
      'Loa HIGEN SoundGo nhỏ gọn mà âm lượng to bất ngờ, bass đánh chắc nịch không bị vỡ tiếng khi mở max! Mang đi dã ngoại chống nước IPX7 quá tiện.',
      'Pin loa trâu thật sự, mở nhạc liên tục cả buổi tiệc BBQ ngoài trời vẫn còn dư pin. Vỏ vải dệt chống trượt cầm rất thích tay.',
      'Giao hàng nhanh, loa nguyên seal chính hãng, kết nối Bluetooth ổn định không bị delay. Săn sale giá quá hời!'
    ],
    mild: [
      'Loa nghe nhạc acoustic và pop rất ổn, nhỏ gọn dễ bỏ balo, nhưng nếu mở phòng rộng quá thì dải bass hơi nhẹ.',
      'Thiết kế loa đẹp, chống nước tốt, tuy nhiên dây treo kèm theo hơi ngắn một chút. Vẫn cho 4 sao.'
    ],
    neu: [
      'Chất âm loa ở mức nghe ổn trong phòng ngủ, không quá xuất sắc nhưng đúng với tầm giá bình dân. Giao hàng bình thường.',
      'Loa kết nối nhanh nhưng âm báo bật/tắt nguồn hơi to, ban đêm mở lên hơi giật mình.'
    ],
    neg2: [
      'Mở âm lượng trên 80% loa hơi bị rè nhẹ ở mấy bài nhiều bass, hộp ngoài bị cấn góc do vận chuyển.',
      'Đặt loa màu đen mà shop giao nhầm màu xanh rêu, nhắn tin xin đổi thì shop phản hồi hơi chậm.'
    ],
    neg1: [
      'Loa mới nghe được 2 ngày thì bị tịt hẳn tiếng dù Bluetooth vẫn báo đã kết nối! Nhắn bảo hành shop trả lời rất hời hợt.',
      'Nhận loa bị trầy xước màng lưới sắt phía trước và thiếu cáp sạc đi kèm. Đóng gói quá cẩu thả!'
    ],
    qa: [
      'Loa SoundGo này có ghép đôi 2 loa cùng lúc (TWS Stereo) để nghe âm thanh vòm được không shop?',
      'Loa có hỗ trợ cắm thẻ nhớ microSD hoặc cổng AUX 3.5mm không ạ?'
    ]
  },
  'HIGEN-CAB-100W': {
    pos: [
      'Cáp sạc Type-C bọc dù 2m siêu dày dặn, chống rối cực tốt. Cắm sạc nhanh cho cả MacBook lẫn điện thoại lên đủ công suất 100W luôn!',
      'Đầu cáp hợp kim nhôm chắc chắn, cắm khít không bị lỏng lẻo. Dây dài 2m nằm trên giường vừa sạc vừa dùng cực kỳ thoải mái.',
      'Mua liền 3 sợi cáp của shop dùng ở nhà và công ty, sợi nào cũng bền đẹp. Giao hàng siêu tốc, đóng gói gọn gàng.'
    ],
    mild: [
      'Dây cáp bọc dù rất chắc chắn, sạc nhanh ổn định, nhưng dây hơi cứng một chút nên cuộn gọn hơi khó.',
      'Sạc nhanh tốt đúng mô tả, dài 2m tiện lợi, mỗi tội giao hàng hơi chậm hơn dự kiến 2 ngày.'
    ],
    neu: [
      'Cáp sạc ổn, truyền dữ liệu bình thường, giá hợp lý. Cần dùng thêm vài tháng xem đầu cáp có bị gãy ngầm không.',
      'Đóng gói túi zip đơn giản, dây dùng sạc điện thoại ổn nhưng mình chưa có máy đo thử đủ 100W không.'
    ],
    neg2: [
      'Cắm vào củ sạc 65W chỉ nhận sạc thường chứ không hiện sạc siêu nhanh, không rõ do chip E-Marker lỗi hay sao.',
      'Đặt 2 sợi cáp dài 2m mà shop giao nhầm 1 sợi 1m và 1 sợi 2m. Mong shop kiểm đơn kỹ hơn.'
    ],
    neg1: [
      'Cáp sạc bị chập chờn ngay lần cắm đầu tiên, nhúc nhích nhẹ là ngắt kết nối sạc! Chất lượng quá kém.',
      'Đầu cắm Type-C bị móp cong không đút vào cổng điện thoại được luôn! Yêu cầu hoàn tiền ngay lập tức.'
    ],
    qa: [
      'Cáp Type-C 100W này có hỗ trợ xuất hình ảnh ra màn hình rời hay chỉ sạc và truyền dữ liệu thôi ạ?'
    ]
  },

  // === SHOP 2: TechZone Gear VN ===
  'TZ-KBD-75': {
    pos: [
      'Bàn phím cơ Gasket Mount gõ cực kỳ êm, âm creamy nghe siêu đã tai, LED RGB sáng đều và đẹp! Build chắc chắn không bị ọp ẹp.',
      'Layout 75% gọn gàng vẫn đủ hàng phím F và mũi tên, kết nối 3 mode Bluetooth/2.4G/dây cực mượt. Keycap PBT nhám không bám dầu.',
      'Đóng gói bọc chống sốc 2 lớp, hộp bàn phím vuông vức đẹp như mới. Shop hỗ trợ gửi link phần mềm chỉnh LED rất nhiệt tình!'
    ],
    mild: [
      'Bàn phím gõ rất sướng tay, hot-swap thay switch dễ, nhưng phần mềm keymap lúc đầu hơi khó làm quen.',
      'Pin bàn phím dùng chế độ tắt LED khá trâu, còn bật full LED thì tầm 3 ngày phải sạc lại. Tổng thể rất đáng tiền.'
    ],
    neu: [
      'Switch mặc định hơi nhẹ tay với người quen gõ nặng như mình, thanh Space hơi có tiếng lọc xọc nhẹ nhưng tự lube lại là ổn.',
      'Bàn phím dùng văn phòng và chơi game tạm ổn trong phân khúc giá rẻ, vỏ nhựa cầm không nặng bằng bản nhôm.'
    ],
    neg2: [
      'Đặt switch Linear êm mà shop giao nhầm sang Clicky gõ kêu to quá trời, không mang lên công ty dùng được.',
      'Đèn LED ở phím Enter bị sai màu nhẹ so với các phím còn lại, nhắn shop hỗ trợ bảo hành chờ phản hồi hơi lâu.'
    ],
    neg1: [
      'Cực kỳ bực mình! Nhận bàn phím về liệt luôn 3 phím E, R, T dù đã thử thay switch dự phòng vào. Hàng lỗi mạch PCB!',
      'Chế độ không dây 2.4G bị mất tín hiệu liên tục không gõ nổi, thiếu cả đầu thu USB receiver trong hộp! Quá tệ.'
    ],
    qa: [
      'Bàn phím 75% này có hỗ trợ hot-swap 5 pin và chuyển đổi layout phím Command/Option cho MacBook không shop?'
    ]
  },
  'TZ-MSE-3395': {
    pos: [
      'Chuột Gaming siêu nhẹ 58g cầm vẩy tâm Valorant/CS2 cực mượt, cảm biến PAW3395 tracking chính xác không bị delay chút nào!',
      'Nút bấm giòn nảy, con lăn êm không bị sượng. Dùng 3 mode linh hoạt cả PC lẫn laptop, pin trâu cả tuần mới cần cắm sạc.',
      'Hàng chính hãng TechZone đóng gói cực kỹ, tặng kèm thêm bộ grip tape dán chống trượt rất có tâm!'
    ],
    mild: [
      'Chuột cầm ôm tay, mắt đọc nhạy, nhưng feet chuột PTFE mặc định hơi mỏng, dùng thêm pad vải mịn thì trượt ngon hơn.',
      'Form chuột hợp tay vừa và nhỏ, ai tay to cầm palm grip sẽ hơi hụt một chút. Giao hàng nhanh, đóng gói ổn.'
    ],
    neu: [
      'Chuột dùng ổn, nhẹ đúng 58g nhưng vỏ nhựa mỏng nên bóp mạnh hai bên hông hơi có cảm giác flex nhẹ.',
      'Chơi game tốt, nhưng pin dùng ở tần số quét cao tụt khá nhanh, hạ về 1000Hz thì dùng bình thường.'
    ],
    neg2: [
      'Dùng mới được 1 tuần nút chuột trái đã có hiện tượng double click nhẹ, nhắn shop hỏi bảo hành phải chờ 2 ngày.',
      'Hộp chuột bị móp nặng góc dưới, con lăn thỉnh thoảng bị nhảy ngược khi cuộn trang web.'
    ],
    neg1: [
      'Chuột nhận về mắt đọc bị nhảy loạn xạ không di chuyển chính xác nổi! Cắm dây vẫn bị giật lag, yêu cầu đổi mới hoàn tiền!',
      'Giao sai màu trắng thay vì đen mà còn thiếu dây cáp sạc paracord đi kèm. CSKH làm ăn thiếu trách nhiệm.'
    ],
    qa: [
      'Shop ơi chuột PAW3395 này có hỗ trợ dongle 4KHz không ạ, gửi mình xin link tải phần mềm chỉnh DPI với.'
    ]
  },
  'TZ-PAD-XL': {
    pos: [
      'Lót chuột khổ lớn 900x400mm trải phủ gọn cả bàn phím lẫn chuột nhìn góc setup sang hẳn! Bề mặt speed di chuột mượt mà.',
      'Đường khâu viền chắc chắn không bị cấn cổ tay, mặt đáy cao su bám bàn cực chặt không hề xê dịch khi vẩy chuột mạnh.',
      'Hình in sắc nét không bị nhòe, dày dặn 4mm kê tay rất êm. Giá quá rẻ so với chất lượng, giao hàng siêu nhanh!'
    ],
    mild: [
      'Lót chuột đẹp, dày dặn, di chuột mượt nhưng mới bóc hộp hơi có mùi cao su nhẹ, phơi chỗ thoáng 1 ngày là hết hẳn.',
      'Bề mặt vải mịn thích tay, mỗi tội hơi dễ bám bụi trắng nên thỉnh thoảng phải lấy khăn ẩm lau lại.'
    ],
    neu: [
      'Lót chuột dùng tạm ổn trong tầm giá sinh viên, mặt vải hơi thiên control hơn speed một chút.',
      'Kích thước chuẩn 90x40cm, độ dày bình thường, giao hàng đúng hẹn không có gì để chê hay khen nổi bật.'
    ],
    neg2: [
      'Đường chỉ bo viền ở góc phải bị bung lỏng một đoạn nhỏ ngay khi mở cuộn ra, đóng gói chỉ bọc nilon mỏng.',
      'Màu in thực tế tối và nhạt hơn nhiều so với ảnh mẫu shop đăng, cuộn bị gập nếp mất mấy ngày mới phẳng.'
    ],
    neg1: [
      'Mùi cao su nồng nặc kinh khủng, giặt phơi 3 ngày vẫn không hết mùi làm đau đầu không để trên bàn làm việc được!',
      'Đặt lót chuột khổ 900x400mm mà shop giao nhầm tấm nhỏ xíu 300x250mm! Nhắn tin khiếu nại không thấy trả lời.'
    ],
    qa: [
      'Lót chuột này có chống thấm nước và giặt bằng nước xà phòng nhẹ được không shop ơi?'
    ]
  },
  'TZ-HDS-71': {
    pos: [
      'Tai nghe chụp tai 7.1 nghe tiếng bước chân trong PUBG cực rõ hướng trái phải! Đệm tai da mềm đeo 3-4 tiếng không bị đau vành tai.',
      'Mic lọc ồn tốt, nói chuyện Discord với đồng đội nghe trong veo không bị lọt tiếng quạt máy. Đèn LED hai bên chụp tai ngầu lắm!',
      'Build khung thép chắc chắn, dây bọc dù dài thoải mái cắm sau thùng PC. Đóng gói cực kỹ, giao hàng rất nhanh.'
    ],
    mild: [
      'Âm thanh vòm 7.1 chơi game rất đã, mic tốt, nhưng đeo mùa hè không bật điều hòa thì đệm da hơi bí nóng tai một chút.',
      'Tai nghe đẹp, chắc chắn, chỉ có nút tăng giảm âm lượng trên dây hơi nhẹ tay dễ chạm nhầm.'
    ],
    neu: [
      'Chơi game ổn, định hướng âm thanh khá nhưng nghe nhạc thì bass hơi nặng và đục nhẹ. Hợp với mục đích gaming hơn.',
      'Trọng lượng tai nghe hơi đầm đầu một chút nếu đeo lâu trên 4 tiếng, tầm giá này chấp nhận được.'
    ],
    neg2: [
      'Mic thu âm hơi nhỏ phải chỉnh boost lên mới nghe rõ, khi tăng boost thì hơi có tiếng rè nền nhẹ.',
      'Hộp tai nghe bị rách góc và đệm đầu có vết xước nhỏ do vận chuyển không chèn xốp chống sốc.'
    ],
    neg1: [
      'Cắm cổng USB vào PC không nhận mic, loa bên phải bị tịt hoàn toàn ngay ngày đầu tiên! Rất thất vọng, yêu cầu hoàn tiền.',
      'Gọng nhựa hai bên rất giòn, mới kéo nhẹ để đeo đã bị nứt kêu rắc! Hàng kém chất lượng không giống mô tả.'
    ],
    qa: [
      'Tai nghe Gaming 7.1 này dùng jack cắm USB hay 3.5mm vậy shop? Có cắm chơi trên điện thoại hoặc PS5 được không ạ?'
    ]
  },

  // === SHOP 3: Lumina Beauty Mall ===
  'LM-SRM-B5': {
    pos: [
      'Serum B5 thấm cực nhanh không hề bị bết dính, mình dùng sau khi nặn mụn 1 tuần thấy da dịu đỏ và phục hồi căng bóng rõ rệt!',
      'Hàng Mall chuẩn chính hãng, check mã vạch đầy đủ, date mới tận 2028. Da nhạy cảm dùng siêu êm không bị châm chích.',
      'Đóng gói chống sốc siêu cẩn thận bọc riêng chai thủy tinh kỹ càng, mua đợt sale còn được shop tặng thêm gói sample nữa!'
    ],
    mild: [
      'Serum cấp ẩm và làm dịu da rất tốt, kết cấu hơi sánh nhẹ nên bôi 2-3 giọt là đủ, bôi nhiều sẽ hơi dính xíu.',
      'Chất lượng serum ưng ý lắm nhưng đơn vị vận chuyển giao hơi chậm mất 5 ngày mới tới, hộp giấy hơi móp góc.'
    ],
    neu: [
      'Mới dùng serum B5 được 5 ngày thấy ẩm da, không kích ứng, còn hiệu quả phục hồi chắc phải hết 1 chai mới đánh giá rõ được.',
      'Chai 30ml dùng ổn, không mùi hương liệu, hiệu quả cấp ẩm ở mức vừa phải so với giá tiền.'
    ],
    neg2: [
      'Đóng gói không siết chặt nắp ống bóp làm serum bị rò rỉ ướt một góc hộp giấy khi nhận hàng. Hơi tiếc vì chất serum cũng tạm được.',
      'Ống dropper hút serum hơi yếu, mỗi lần bóp lên được ít dung dịch, nhắn hỏi shop cách bảo quản chờ lâu mới rep.'
    ],
    neg1: [
      'Quá sợ hãi! Thoa serum B5 xong sáng hôm sau mặt nổi mẩn đỏ li ti và ngứa rát dù shop cam kết an toàn cho da nhạy cảm!',
      'Chai serum giao cận date chỉ còn 2 tháng nữa hết hạn mà không hề báo trước, màu dung dịch hơi ngả vàng đục. Yêu cầu hoàn tiền!'
    ],
    qa: [
      'Shop ơi da mình đang dùng retinol 0.5% thì thoa serum B5 này trước hay sau bước retinol để phục hồi tốt nhất ạ?'
    ]
  },
  'LM-SUN-50': {
    pos: [
      'Kem chống nắng nâng tông tự nhiên cực kỳ, không bị trắng bệch hay vệt trắng! Kiềm dầu vùng chữ T đỉnh suốt 6 tiếng đi làm.',
      'Chất kem dạng sữa dễ tán, thấm nhanh khô ráo không cay mắt. Hàng chính hãng Lumina đóng gói có seal niêm phong đầy đủ.',
      'Mua tuýp thứ 3 rồi vẫn mê em kem chống nắng này, ra nắng gắt da không bị sạm đen, dùng thay lớp lót trang điểm nhẹ rất xinh!'
    ],
    mild: [
      'Kem chống nắng nâng tông đẹp, ráo mặt nhưng ai da quá khô cần dưỡng ẩm kỹ trước để không bị lộ vảy da ở cánh mũi.',
      'Khả năng chống nắng và kiềm dầu ổn áp, mùi thơm nhẹ dễ chịu, chỉ tiếc giao hàng hơi lâu hơn dự kiến 2 ngày.'
    ],
    neu: [
      'Kiềm dầu ở mức trung bình khoảng 3-4 tiếng là vùng mũi bắt đầu hơi bóng nhẹ, cần dặm thêm phấn phủ.',
      'Tuýp 50ml nhỏ gọn dễ mang đi làm, nâng tông nhẹ tự nhiên nhưng khả năng che khuyết điểm gần như không có.'
    ],
    neg2: [
      'Chất kem hơi đặc, tán không nhanh tay dễ bị vón cục thành ghét trên mặt khi bôi chồng lên lớp dưỡng ẩm.',
      'Giao hàng hộp giấy bị bẹp dúm, kem chống nắng có mùi hơi nồng hơn lô cũ mình từng mua.'
    ],
    neg1: [
      'Bôi kem chống nắng xong bị cay mắt chảy nước mắt liên tục và gây bít tắc lỗ chân lông nổi mụn ẩn đầy trán! Quá thất vọng.',
      'Tuýp kem bị rách seal bạc bên trong và có dấu hiệu bị bóp dở như hàng đã mở thử! Không dám bôi lên mặt, đòi hoàn tiền.'
    ],
    qa: [
      'Kem chống nắng SPF50+ này có kháng nước đi biển được không ạ, và bà bầu có dùng an toàn không shop?'
    ]
  },
  'LM-CLN-150': {
    pos: [
      'Sữa rửa mặt pH 5.5 cực kỳ dịu nhẹ, rửa xong da sạch thoáng mà vẫn giữ được độ ẩm mềm mịn không hề khô căng kin kít!',
      'Dạng gel tạo bọt mịn vừa phải, không chứa hương liệu gắt nên da mụn nhạy cảm dùng siêu yên tâm. Tuýp 150ml dùng mãi không hết.',
      'Đóng gói quấn màng co chắc chắn chống bật nắp khi vận chuyển, giao hàng nhanh và chuẩn hàng chính hãng.'
    ],
    mild: [
      'Rửa mặt xong da rất mềm và dịu, nhưng vì dịu nhẹ nên buổi tối vẫn cần dùng nước tẩy trang kỹ trước khi rửa mặt nhé.',
      'Sản phẩm chất lượng tốt, giá sale hợp lý, chỉ tiếc shipper giao hàng hơi chậm một ngày.'
    ],
    neu: [
      'Sữa rửa mặt ít bọt nên bạn nào thích cảm giác nhiều bọt rửa sạch sâu sẽ thấy hơi lạ tay, nhưng dùng buổi sáng khá ổn.',
      'Làm sạch ở mức cơ bản, dịu nhẹ không kích ứng nhưng không thấy giảm mụn rõ rệt như kỳ vọng.'
    ],
    neg2: [
      'Nắp bật tuýp sữa rửa mặt bị lỏng, nhận hàng bị chảy một ít gel dính đầy bên ngoài chai.',
      'Với da siêu dầu mùa hè thì loại này làm sạch hơi nhẹ quá, rửa xong vẫn thấy hơi nhờn vùng mũi.'
    ],
    neg1: [
      'Rửa xong mặt bị căng rát và đỏ ửng hai bên gò má, nghi sản phẩm bảo quản không tốt bị biến chất! Yêu cầu hoàn hàng.',
      'Đặt sữa rửa mặt 150ml mà shop giao nhầm chai mini 50ml, nhắn tin khiếu nại chờ 2 ngày chưa thấy giải quyết!'
    ],
    qa: [
      'Sữa rửa mặt pH 5.5 này có dùng chung với máy rửa mặt tạo bọt được không shop ơi?'
    ]
  },
  'LM-LIP-08': {
    pos: [
      'Son kem lì màu Đỏ Đất tôn da đỉnh thật sự, da ngăm đánh lên cũng trắng răng sáng mặt! Chất son mịn như nhung không lộ vân môi.',
      'Đánh lên môi nhẹ tênh không bị khô căng, ăn uống nhẹ vẫn giữ lớp tint hồng đỏ tự nhiên cực xinh. Thiết kế vỏ son nhám cầm sang lắm!',
      'Shop tư vấn chọn màu siêu có tâm, giao hàng nhanh có bọc chống sốc cẩn thận không lo trầy vỏ son.'
    ],
    mild: [
      'Chất son mịn đẹp, dễ tán lòng môi, nhưng màu Đỏ Đất ngoài đời hơi trầm hơn ảnh swatch mẫu dưới ánh đèn một tông.',
      'Son lên màu chuẩn, mùi thơm vani nhẹ dễ chịu, độ bám màu tầm 4 tiếng nếu ăn đồ dầu mỡ thì cần dặm lại.'
    ],
    neu: [
      'Màu son xinh hợp đi học đi làm, nhưng đầu cọ lấy hơi nhiều son mỗi lần rút ra nên phải gạt bớt ở miệng lọ.',
      'Chất son ổn so với tầm giá bình dân, độ lì trung bình, dùng thêm son dưỡng trước thì mướt hơn.'
    ],
    neg2: [
      'Đặt màu Đỏ Đất #08 mà shop gửi nhầm sang màu Cam Cháy! Nhắn tin xin đổi màu mà CSKH phản hồi chậm quá.',
      'Son hơi bị bột và khô môi sau khoảng 2 tiếng sử dụng, vỏ hộp giấy bị móp méo khi nhận.'
    ],
    neg1: [
      'Cây son nhận về bị gãy đầu cọ bên trong lọ và có mùi dầu cũ hắc cực kỳ khó chịu! Không dám đánh lên môi, đòi hoàn tiền!',
      'Màu son hoàn toàn khác xa hình quảng cáo, chất son loang lổ không đều màu. Phí tiền quá thất vọng!'
    ],
    qa: [
      'Son Velvet Tint màu Đỏ Đất này có kén da ngăm không shop? Có bị dây nhiều ra khẩu trang không ạ?'
    ]
  },

  // === SHOP 4: UrbanWear Studio ===
  'UW-JKT-01': {
    pos: [
      'Áo khoác gió 2 lớp chống nước tốt thật sự, đi mưa phùn nước trôi tuột không thấm vào trong! Form rộng unisex mặc cực kỳ đứng dáng.',
      'Vải dù mềm không bị sột soạt khó chịu, có lớp lưới lót thoáng khí và túi trong sâu đựng vừa điện thoại ví tiền rất tiện.',
      'Đường may tỉ mỉ không hề có chỉ thừa, khóa kéo YKK mượt mà. Giao hàng nhanh, mở gói áo thơm phức!'
    ],
    mild: [
      'Áo khoác đẹp, chống gió rất tốt nhưng form rộng hơn bảng size chút xíu, bạn nào thích mặc vừa vặn nên lùi 1 size nhé.',
      'Chất lượng áo xứng đáng 5 sao, màu bên ngoài đẹp hơn ảnh, chỉ tiếc shipper giao hơi chậm mất 4 ngày.'
    ],
    neu: [
      'Áo mặc đi nắng đi gió mùa thu thì hợp lý, còn mùa đông lạnh sâu thì vải hơi mỏng cần mặc thêm áo len bên trong.',
      'Thiết kế áo khoác basic dễ phối đồ, mũ áo hơi rộng một chút khi đội đi xe máy.'
    ],
    neg2: [
      'Đặt áo khoác size M màu đen mà shop giao nhầm size XL màu xám! Nhắn đổi size chờ mãi mới thấy shop phản hồi.',
      'Khóa kéo áo hơi bị rít ở đoạn cổ và có vài sợi chỉ thừa ở bo tay áo, khâu kiểm hàng chưa kỹ.'
    ],
    neg1: [
      'Quảng cáo chống nước mà đi mưa nhỏ 5 phút đã thấm ướt sũng cả áo trong! Đường may nách áo bị bung chỉ rách ngay lần mặc đầu!',
      'Áo có vết ố bẩn đen ở vạt trước như hàng tồn kho, nhắn tin khiếu nại shop trả lời cộc lốc không hỗ trợ phí đổi trả.'
    ],
    qa: [
      'Shop ơi mình cao 1m72 nặng 65kg mặc áo khoác gió này size L hay XL để khoác ngoài hoodie thoải mái ạ?'
    ]
  },
  'UW-TEE-250': {
    pos: [
      'Áo thun cotton 250GSM dày dặn cầm nặng tay cực thích! Cổ áo bo dày không bị giãn nhão sau nhiều lần giặt máy, form boxy mặc lên tôn dáng lắm.',
      'Vải 100% cotton thấm hút mồ hôi siêu mát, không bị xù lông hay ra màu. Mua liền 3 màu trắng đen be mặc thay đổi cả tuần!',
      'Đóng gói túi zip có logo thương hiệu xịn xò, giao hàng siêu nhanh. Rất ưng ý với chất lượng local brand này!'
    ],
    mild: [
      'Áo vải dày đẹp, đường may chắc chắn nhưng chiều dài áo form boxy hơi ngắn nhẹ so với người cao trên 1m80.',
      'Màu trắng kem ngoài đời hơi ngả vàng nhẹ hơn ảnh studio một chút, nhưng mặc rất mát và đứng form.'
    ],
    neu: [
      'Chất vải 250GSM khá dày nên mặc trưa hè nắng gắt ngoài trời sẽ hơi ấm, ngồi phòng điều hòa thì thoải mái.',
      'Áo mặc tạm ổn trong tầm giá, giặt lần đầu hơi co nhẹ khoảng 1cm nhưng vẫn mặc vừa.'
    ],
    neg2: [
      'Áo màu đen giặt lần đầu bị ra màu khá nhiều làm hơi dính sang đồ khác, mong shop cải thiện công nghệ nhuộm.',
      'Đặt form boxy size L mà chiều ngang hơi chật hơn thông số bảng size shop ghi, phản hồi tin nhắn đổi hàng hơi lâu.'
    ],
    neg1: [
      'Vải pha nilon nóng bí chứ không phải 100% cotton 250GSM như quảng cáo! Giặt 2 nước đã xù lông đầy bề mặt áo, quá thất vọng!',
      'Nhận áo bị thủng một lỗ nhỏ ở gần cổ áo và mùi vải ẩm mốc cực khó chịu. Yêu cầu trả hàng hoàn tiền!'
    ],
    qa: [
      'Áo thun 250GSM màu trắng có bị mỏng lộ áo trong không shop? Giặt máy có bị co rút form không ạ?'
    ]
  },
  'UW-PNT-CRG': {
    pos: [
      'Quần kaki túi hộp ống rộng mặc lên chuẩn style streetwear cực chất! Vải kaki mềm đứng form không bị cứng đơ, nhiều túi đựng đồ siêu tiện.',
      'Cạp quần có dây rút điều chỉnh thoải mái, đường chỉ diễu nổi cực kỳ chắc chắn. Mình cao 1m70 mặc size L vừa đẹp chạm gót giày.',
      'Giao hàng nhanh, quần đóng gói cẩn thận thơm tho không bị nhăn nhúm. Sẽ ủng hộ thêm màu rêu!'
    ],
    mild: [
      'Quần lên form rất đẹp, chất kaki ổn nhưng ống quần hơi dài một chút với bạn dưới 1m65, xắn gấu hoặc rút dây bo ống là đẹp.',
      'Túi hộp may đẹp chắc chắn, chỉ có cúc khuy bấm hơi chặt lúc mới mặc vài lần đầu.'
    ],
    neu: [
      'Chất vải kaki độ dày vừa phải, mặc mát nhưng đi ngồi lâu hơi dễ nhăn ở phần đầu gối.',
      'Quần mặc tạm ổn so với giá tiền, màu xanh rêu ngoài đời hơi đậm hơn trên ảnh một chút.'
    ],
    neg2: [
      'Đường may ở nắp túi hộp bị lệch và sót khá nhiều chỉ thừa, khóa kéo quần hơi kẹt nhẹ.',
      'Shop giao nhầm màu kem thay vì màu đen mình đặt, thủ tục gửi đổi lại mất thời gian quá.'
    ],
    neg1: [
      'Quần mặc mới được 2 buổi đã bung toạc đường chỉ đũng quần và rớt mất cúc bấm! Chất lượng gia công quá tệ!',
      'Vải mỏng dính và thô ráp hoàn toàn không giống hình mẫu mặc! Giặt xong phai màu loang lổ, không mặc nổi.'
    ],
    qa: [
      'Quần kaki túi hộp này ở gấu quần có dây rút bo ống thành jogger được không shop ơi?'
    ]
  },
  'UW-CAP-04': {
    pos: [
      'Mũ lưỡi trai vải cotton wash lên màu vintage cực xịn, chữ thêu nổi sắc nét không có chỉ thừa! Form mũ ôm đầu đẹp, che nắng tốt.',
      'Khóa kim loại phía sau chỉnh size chắc chắn không bị tuột, đội đi chơi chụp ảnh hợp mọi outfit. Đóng gói trong hộp carton nên mũ giữ nguyên form!',
      'Giao hàng nhanh, giá sale quá rẻ mà chất lượng ngang mấy hãng lớn. Rất hài lòng!'
    ],
    mild: [
      'Mũ đẹp, chất vải mềm đội thoáng đầu, nhưng vành mũ hơi cong sẵn nên ai thích vành phẳng có thể uốn nhẹ lại.',
      'Màu wash nhìn rất cá tính, chỉ tiếc hộp đựng mũ hơi bị móp một bên khi shipper giao tới.'
    ],
    neu: [
      'Form mũ hơi nông một chút với người đầu to, bạn nào đầu nhỏ hoặc trung bình đội sẽ vừa vặn hơn.',
      'Chất lượng mũ ở mức ổn áp so với giá, dây chỉnh phía sau hơi ngắn nếu nới rộng hết cỡ.'
    ],
    neg2: [
      'Shop đóng gói mũ bằng túi nilon không có hộp cứng nên nhận về phần chóp mũ bị bẹp gãy nếp nhăn hết!',
      'Chữ thêu trên mũ bị lệch nhẹ và màu xanh navy nhạt hơn ảnh mẫu khá nhiều.'
    ],
    neg1: [
      'Mũ bị bung hẳn khóa cài kim loại phía sau ngay khi vừa thử đội lên đầu! Mùi thuốc nhuộm hắc cực kỳ khó chịu, yêu cầu hoàn tiền!',
      'Giao sai hoàn toàn mẫu mũ khác, nhắn tin shop gửi ảnh đối chiếu mà 3 ngày không ai trả lời!'
    ],
    qa: [
      'Mũ lưỡi trai này có hộp giấy bảo vệ form khi gửi hàng đi tỉnh không shop? Vòng đầu 58cm đội có vừa không ạ?'
    ]
  },

  // === SHOP 5: ElectroMart Flagship ===
  'EM-AFR-65L': {
    pos: [
      'Nồi chiên không dầu 6.5L cửa kính trong suốt siêu tiện, nhìn thấy đồ ăn chín vàng giòn rụm bên trong mà không cần rút khay ra! Nướng nguyên con gà 1.5kg thoải mái.',
      'Bảng điều khiển cảm ứng tiếng Việt nhạy và dễ dùng, quạt đối lưu chạy êm ru. Lớp chống dính lòng nồi rất dày, rửa cực kỳ nhàn!',
      'Đóng gói 2 lớp thùng carton chắc chắn, hàng chính hãng có phiếu bảo hành điện tử 24 tháng. Giao hàng hỏa tốc quá chuyên nghiệp!'
    ],
    mild: [
      'Nồi chiên nướng đồ ăn rất ngon và đều nhiệt, nhưng lần đầu chạy có hơi mùi nhựa mới nhẹ, làm sạch chạy không tải 10 phút với vỏ chanh là hết.',
      'Dung tích 6.5L rộng rãi cho gia đình 4 người, chỉ có dây nguồn hơi ngắn phải cắm gần ổ điện bếp.'
    ],
    neu: [
      'Nồi hoạt động ổn định, nhiệt chuẩn nhưng khi hoạt động phần mặt kính phía trước tỏa nhiệt khá nóng cần cẩn thận nếu có trẻ nhỏ.',
      'Các chế độ cài sẵn dùng ổn, nhưng nướng khoai tây vẫn nên đảo 1 lần giữa chừng cho vàng đều hai mặt.'
    ],
    neg2: [
      'Khay chiên đẩy vào hơi bị kít nhẹ một bên, thùng hàng bên ngoài bị móp góc khá mạnh do vận chuyển.',
      'Nhắn tin hỏi shop cách kích hoạt bảo hành điện tử của nồi chiên nhưng CSKH trả lời rất chậm và thiếu rõ ràng.'
    ],
    neg1: [
      'Nhận nồi chiên về cắm điện không lên nguồn, màn hình cảm ứng liệt hoàn toàn! Nồi to nặng đóng gói gửi trả lại cực kỳ mất công!',
      'Lớp chống dính khay chiên bị bong tróc mảng lớn chỉ sau 3 lần sử dụng dù chỉ rửa bằng bọt biển mềm! Quá thất vọng!'
    ],
    qa: [
      'Nồi chiên không dầu 6.5L này công suất bao nhiêu W ạ? Lòng nồi có tháo rời bỏ vào máy rửa bát được không shop?'
    ]
  },
  'EM-VAC-PRO': {
    pos: [
      'Máy hút bụi cầm tay không dây lực hút 22000Pa mạnh bất ngờ, hút sạch bong lông mèo và bụi mịn trên ghế sofa lẫn thảm! Trọng lượng nhẹ chị em cầm dọn nhà không mỏi tay.',
      'Đi kèm đủ đầu hút khe, đầu hút giường nệm và ống nối dài cực tiện, tháo hộp bụi đổ rác chỉ bằng 1 nút bấm rất vệ sinh.',
      'Hàng chính hãng nguyên hộp, giao nhanh trong 24h. Pin dùng chế độ tiêu chuẩn hút trọn căn hộ 70m2 vẫn còn dư!'
    ],
    mild: [
      'Lực hút rất tốt, thiết kế đẹp hiện đại nhưng bật chế độ Turbo max thì pin chỉ trụ được khoảng 12-15 phút.',
      'Máy hút sạch bụi mịn, dễ vệ sinh màng lọc, chỉ tiếc độ ồn ở mức công suất cao hơi to một chút.'
    ],
    neu: [
      'Hút sàn gỗ và gạch men rất sạch, nhưng hút trên thảm lông dày thì lực hơi giảm cần đi qua 2 lượt.',
      'Thời gian sạc đầy pin mất khoảng 4 tiếng, hơi lâu một chút nhưng dùng hàng ngày thì vẫn ổn.'
    ],
    neg2: [
      'Khớp nối ống dài với thân máy hơi lỏng nhẹ khi đẩy mạnh, nhận hàng bị thiếu mất đầu hút chổi tròn nhỏ.',
      'Pin máy hút bụi tụt nhanh hơn quảng cáo, nhắn shop hỏi mua thêm pin dự phòng mãi chưa thấy phản hồi.'
    ],
    neg1: [
      'Máy hút bụi chạy được 3 phút là tự ngắt và có mùi khét động cơ! Gửi yêu cầu bảo hành mà shop đùn đẩy trách nhiệm, quá tệ!',
      'Củ sạc đi kèm bị hỏng không vào điện, thân máy có vết xước sâu như hàng đã qua sử dụng. Yêu cầu hoàn tiền ngay!'
    ],
    qa: [
      'Shop có bán lẻ màng lọc HEPA thay thế cho máy hút bụi không dây này không ạ? Bao lâu nên thay lọc 1 lần?'
    ]
  },
  'EM-AIR-H13': {
    pos: [
      'Máy lọc không khí chạy chế độ Sleep ban đêm siêu êm không nghe một tiếng động nào, ngủ ngon hẳn! Cảm biến bụi mịn PM2.5 cực nhạy, nấu ăn xong là đèn tự báo đỏ và tăng tốc lọc.',
      'Bộ lọc HEPA H13 khử mùi đồ ăn và lông thú cưng trong phòng ngủ 25m2 cực kỳ hiệu quả, sáng dậy không còn bị nghẹt mũi dị ứng nữa.',
      'Thiết kế màu trắng tối giản sang trọng, đóng gói cẩn thận nguyên đai nguyên kiện. Giao hàng nhanh đúng hẹn!'
    ],
    mild: [
      'Máy lọc khí rất tốt và êm, nhưng đèn LED hiển thị chỉ số bụi ban đêm hơi sáng nếu quên bật chế độ tắt đèn màn hình.',
      'Lọc bụi mịn nhanh, nhỏ gọn dễ di chuyển, chỉ tiếc dây điện hơi ngắn một chút so với vị trí ổ cắm phòng mình.'
    ],
    neu: [
      'Dùng cho phòng ngủ 15-20m2 thì rất hợp, còn đặt phòng khách rộng 40m2 thì tốc độ lọc hơi chậm.',
      'Máy chạy ổn định, cảm biến hoạt động bình thường, cần dùng vài tháng xem chi phí thay lõi lọc thế nào.'
    ],
    neg2: [
      'Quạt bên trong có tiếng kêu rè nhẹ khi chạy ở mức gió số 2, hộp carton bên ngoài bị rách thủng một lỗ khi giao tới.',
      'Không có ứng dụng kết nối điều khiển qua điện thoại như mình tưởng, nút cảm ứng đôi lúc phải chạm 2 lần mới ăn.'
    ],
    neg1: [
      'Nhận máy lọc không khí về bị nứt vỡ vỏ nhựa ở chân đế và quạt kêu lạch cạch cực to không ngủ nổi! Yêu cầu đổi mới hoàn tiền!',
      'Bên trong máy giao thiếu luôn lõi lọc HEPA H13!! Mở nắp sau ra trống không, không hiểu shop kiểm hàng kiểu gì!'
    ],
    qa: [
      'Màng lọc HEPA H13 của máy này dùng được bao nhiêu tháng và giá lõi thay thế chính hãng bên shop là bao nhiêu ạ?'
    ]
  },
  'EM-KET-18L': {
    pos: [
      'Ấm siêu tốc đun đầy 1.8L nước sôi cực nhanh chỉ khoảng 4 phút, vỏ 2 lớp cách nhiệt sờ bên ngoài chỉ hơi âm ấm rất an toàn cho nhà có trẻ nhỏ!',
      'Lòng ấm Inox 304 đúc liền khối không có mối hàn nên không lo rò rỉ hay bám cặn, nước đun xong hoàn toàn không bị mùi nhựa.',
      'Đế xoay 360 độ chắc chắn, tự ngắt điện chính xác khi nước sôi. Giá quá hời, giao hàng nhanh và đóng gói kỹ.'
    ],
    mild: [
      'Ấm đun nhanh, vỏ chống bỏng tốt, nhưng nắp ấm mở góc khoảng 70 độ nên lúc đưa tay vào cọ rửa hơi hẹp chút.',
      'Thiết kế đẹp, màu sang, khi đun nước gần sôi tiếng hơi rì rào lớn một chút nhưng tắt ngay khi sôi nên không sao.'
    ],
    neu: [
      'Ấm dùng ổn trong tầm giá gia đình, dây điện cuốn dưới đế hơi ngắn khoảng 60cm.',
      'Đun sôi nhanh bình thường, dung tích 1.8L đủ pha trà cà phê và mì gói hàng ngày.'
    ],
    neg2: [
      'Nút bấm bật nắp trên tay cầm hơi cứng kẹt, bấm mấy lần mới bật lên được. Giao hàng chậm 2 ngày.',
      'Nước đun sôi xong ấm chậm tự ngắt mất gần 15 giây hơi tốn điện và bốc nhiều hơi nước.'
    ],
    neg1: [
      'Ấm bị rò nước ở đáy ngay lần đun đầu tiên cực kỳ nguy hiểm về điện! Quá sợ hãi, yêu cầu hoàn hàng hoàn tiền ngay!',
      'Cắm điện bật công tắc đèn không sáng, ấm chết hẳn không nóng chút nào! Hàng lỗi mà shop phản hồi bảo hành quá chậm.'
    ],
    qa: [
      'Ấm siêu tốc này lòng inox 304 có chế độ giữ ấm 55 độ pha sữa hay chỉ đun sôi 100 độ tự ngắt thôi shop?'
    ]
  },

  // === SHOP 6: FreshHome Living ===
  'FH-BTL-900': {
    pos: [
      'Bình giữ nhiệt Inox 316 giữ đá đỉnh thật sự! Mình bỏ đá từ 8h sáng đi làm tới 9h tối về vẫn còn hơn nửa ly đá, vỏ ngoài không hề bị đọng sương ướt bàn.',
      'Dung tích 900ml đựng đủ nước uống cả buổi, có quai xách và ống hút silicon mềm cực tiện khi lái xe hoặc ngồi văn phòng.',
      'Màu pastel ngoài đời xinh xỉu, lòng inox sáng bóng không mùi kim loại. Đóng gói chống sốc kỹ, giao hàng siêu nhanh!'
    ],
    mild: [
      'Bình giữ nhiệt cực lâu, đẹp mắt nhưng phần ống hút hơi cứng nhẹ và bình 900ml đổ đầy nước cầm hơi nặng tay.',
      'Rất ưng khả năng giữ lạnh, tặng kèm cọ rửa ống hút chu đáo, chỉ có hộp giấy bên ngoài bị móp góc nhẹ.'
    ],
    neu: [
      'Giữ lạnh rất tốt khoảng 12 tiếng, còn giữ nước nóng thì tầm 6 tiếng là còn âm ấm. Phù hợp mang nước đá đi làm hơn.',
      'Bình đẹp, sơn nhám bền nhưng thân bình hơi to nên không vừa một số hộc để ly nhỏ trên xe.'
    ],
    neg2: [
      'Gioăng cao su ở nắp hơi lỏng nên bỏ bình nằm ngang trong balo bị rỉ nước ra ngoài, mong shop kiểm tra lại nắp.',
      'Đặt bình màu kem mà shop giao nhầm màu xanh đậm, nhắn xin đổi màu đợi cả ngày chưa thấy trả lời.'
    ],
    neg1: [
      'Bình giữ nhiệt bị mất chân không! Đổ nước nóng vào là vỏ ngoài nóng bỏng tay, bỏ đá 1 tiếng đã tan sạch và đọng nước đầy ngoài vỏ. Yêu cầu hoàn tiền!',
      'Thân bình bị móp một vết sâu ở đáy và tróc sơn ngay khi mở hộp vì chỉ bọc 1 lớp xốp mỏng! Quá thất vọng.'
    ],
    qa: [
      'Bình giữ nhiệt 900ml Inox 316 này có đựng được trà chanh hay cà phê sữa mà không bị bám mùi không shop?'
    ]
  },
  'FH-LMP-LED': {
    pos: [
      'Đèn bàn học LED ánh sáng dịu mắt, không bị nhấp nháy quay camera điện thoại kiểm tra cực êm! Có 3 chế độ ánh sáng trắng/vàng/trung tính và chỉnh độ sáng cảm ứng rất nhạy.',
      'Cần đèn gập xoay linh hoạt mọi góc độ, thiết kế tối giản sang trọng để bàn làm việc rất đẹp. Đóng gói kỹ, giao hàng nhanh!',
      'Mua cho bé lớp 3 ngồi học bài buổi tối sáng rõ đều cả trang vở không bị lóa mắt. Rất đáng tiền!'
    ],
    mild: [
      'Ánh sáng đèn rất đẹp và chống mỏi mắt, nhưng phím cảm ứng chạm trên chân đế hơi nhạy, quẹt nhẹ tay qua là đổi chế độ.',
      'Đèn dùng tốt, nhỏ gọn nhưng dây sạc đi kèm không có củ sạc rời mà chỉ có cáp USB.'
    ],
    neu: [
      'Độ sáng mức cao nhất đủ học bài và đọc sách cá nhân, còn nếu chiếu sáng cho cả bàn làm việc rộng 1m4 thì hơi nhỏ.',
      'Chân đế đèn bằng nhựa hơi nhẹ nên nếu kéo cần đèn vươn hết cỡ ra phía trước sẽ hơi chông chênh.'
    ],
    neg2: [
      'Chế độ pin tích điện dùng chỉ được tầm 1 tiếng là ánh sáng yếu hẳn, chủ yếu vẫn phải cắm dây trực tiếp.',
      'Nhận đèn bị trầy nhẹ mặt cảm ứng và giao hàng chậm hơn dự kiến 3 ngày.'
    ],
    neg1: [
      'Đèn học nhận về bị nứt chân đế và ánh sáng nhấp nháy chập chờn liên tục hại mắt hơn cả đèn thường! Yêu cầu hoàn hàng hoàn tiền!',
      'Cắm nguồn không lên đèn, nút cảm ứng liệt hoàn toàn! Nhắn tin bảo hành shop xem xong không phản hồi.'
    ],
    qa: [
      'Đèn bàn học LED này dùng cắm điện trực tiếp hay có pin sạc tích điện khi mất điện không shop ơi?'
    ]
  },
  'FH-FAN-5K': {
    pos: [
      'Quạt tích điện mini để bàn mà gió mạnh mát bất ngờ! Pin 5000mAh mang lên văn phòng bật mức 2 chạy liên tục từ sáng tới chiều vẫn còn pin.',
      'Thiết kế gấp gọn bỏ túi xách mang đi du lịch hay phòng lúc mất điện mùa hè quá tuyệt vời! Chạy mức 1-2 êm ru không ảnh hưởng đồng nghiệp.',
      'Hàng đẹp chuẩn mô tả, đóng gói chắc chắn giao siêu nhanh. Săn sale mua 2 cái dùng ở nhà và công ty rất ưng!'
    ],
    mild: [
      'Gió mát, pin trâu, gấp gọn tiện lợi nhưng bật mức gió mạnh nhất số 4 thì tiếng cánh quạt hơi vù vù một chút.',
      'Quạt đẹp, có màn hình báo pin rất tiện, chỉ tiếc thời gian sạc đầy cục pin 5000mAh hơi lâu mất khoảng 4 tiếng.'
    ],
    neu: [
      'Quạt dùng cá nhân để gần mặt bàn làm việc thì mát, để xa quá 1m gió tản nhẹ hơn. Giá này cũng hợp lý.',
      'Chất liệu nhựa ABS nhìn ổn nhưng khớp gập hơi cứng lúc mới mở lần đầu.'
    ],
    neg2: [
      'Pin dùng thực tế bật mức 3 chỉ được khoảng 2 tiếng là tắt chứ không trâu như quảng cáo 5000mAh.',
      'Lồng quạt hơi lỏng, khi chạy mức mạnh hơi bị rung nhẹ trên mặt bàn kính.'
    ],
    neg1: [
      'Quạt sạc không vào pin, rút dây ra là tắt ngúm luôn! Cánh quạt bị cạ vào lồng kêu lạch cạch cực kỳ khó chịu. Đòi hoàn tiền!',
      'Nhận hàng bị gãy khớp gập chân đế không đứng được trên bàn! Đóng gói sơ sài quá thất vọng.'
    ],
    qa: [
      'Quạt mini 5000mAh này lồng quạt phía trước có tháo ra lau bụi cánh quạt được không shop?'
    ]
  },
  'FH-BOX-3T': {
    pos: [
      'Hộp cơm giữ nhiệt 3 tầng Inox dày dặn, gioăng silicon ở từng ngăn siêu kín không hề bị đổ canh ra túi! Tặng kèm túi vải chống thấm và bộ đũa muỗng quá xịn.',
      'Sáng 7h đựng cơm canh nóng mang đi làm tới 12h trưa mở ra vẫn còn nóng hổi thơm ngon! 3 ngăn tách riêng cơm, đồ mặn và canh rất sạch sẽ.',
      'Rửa cực dễ không bị bám dầu mỡ hay ám mùi thức ăn. Giao hàng nhanh, đóng gói cẩn thận không bị trầy xước.'
    ],
    mild: [
      'Hộp cơm đẹp, kín nước, giữ ấm tốt nhưng tầng trên cùng hơi nhỏ một chút với các bạn nam ăn nhiều cơm.',
      'Túi giữ nhiệt đi kèm xinh và chắc chắn, nhưng khóa kéo túi hơi khít phải xếp hộp thẳng mới kéo dễ.'
    ],
    neu: [
      'Hộp giữ ấm ổn khoảng 4 tiếng, nếu trời lạnh quá thì tới trưa thức ăn còn ấm nhẹ chứ không nóng bỏng.',
      'Thiết kế 3 tầng gọn đẹp nhưng tổng trọng lượng khi đựng đầy thức ăn cầm hơi nặng tay một chút.'
    ],
    neg2: [
      'Ngăn đựng canh bị hở nhẹ nắp nhựa nếu nghiêng mạnh túi khi chạy xe máy, bị rỉ một ít nước ra ngoài.',
      'Nhận hộp cơm bị thiếu bộ đũa thìa tặng kèm như trong mô tả, nhắn shop bổ sung phản hồi khá chậm.'
    ],
    neg1: [
      'Nắp khóa nhựa của hộp cơm bị nứt gãy ngay lần đầu bấm đóng! Không thể đậy kín được, hàng kém chất lượng yêu cầu hoàn tiền!',
      'Hộp inox mỏng tang và có vết gỉ ố nhẹ ở vành miệng hộp! Đồ đựng thức ăn mà chất lượng thế này không dám dùng.'
    ],
    qa: [
      'Các ngăn inox của hộp cơm 3 tầng này có tháo rời cho vào lò vi sóng hâm nóng trực tiếp được không ạ?'
    ]
  },

  // === SHOP 7: TikiBook & Stationery Hub ===
  'TB-BK-AI26': {
    pos: [
      'Sách bìa cứng in giấy cực kỳ đẹp, chữ sắc nét trình bày khoa học dễ đọc! Nội dung về Tư duy hệ thống & ứng dụng AI rất thực tế cho dân kinh doanh và làm sản phẩm.',
      'TikiBook đóng gói siêu có tâm: bọc màng co mới tinh kèm bọc chống sốc và bìa carton cứng nên 4 góc sách vuông đét không một vết cấn!',
      'Giao hàng Tiki siêu tốc nhận sách trong ngày, có bookmark tặng kèm rất dễ thương. Rất đáng đọc năm 2026!'
    ],
    mild: [
      'Nội dung sách rất hay và cập nhật nhiều case study thực tế, chỉ tiếc gáy sách bị cấn nhẹ một vết xíu khi vận chuyển.',
      'Sách in đẹp, giấy chống lóa đọc lâu không mỏi mắt, nhưng vài chương đầu hơi nhiều thuật ngữ kỹ thuật cần đọc chậm.'
    ],
    neu: [
      'Sách phù hợp cho quản lý và người mới tiếp cận AI ứng dụng, ai chuyên sâu kỹ thuật lập trình sẽ thấy hơi tổng quan.',
      'Chất lượng giấy và bản in ổn, giao hàng đúng hẹn như dự kiến.'
    ],
    neg2: [
      'Đóng gói chỉ cho vào túi giấy mỏng không có chống sốc làm dập hết 4 góc bìa cứng, nhìn xót quyển sách quá shop ơi!',
      'Sách có mấy trang bị dính mép giấy chưa cắt đứt hẳn phải tự rọc cẩn thận, giao hàng cũng hơi chậm.'
    ],
    neg1: [
      'Sách bị lỗi in ấn nghiêm trọng: thiếu hẳn 16 trang giữa chương 4 và in lặp trang ở chương 5! Quá thất vọng, yêu cầu đổi quyển mới!',
      'Nhận sách bị rách bìa áo bên ngoài và có vết bẩn mực đen lem lên trang đầu! Không hiểu khâu kiểm kho làm ăn kiểu gì.'
    ],
    qa: [
      'Shop ơi cuốn sách bìa cứng này là bản tái bản mới nhất 2026 có kèm mã QR tải tài liệu bài tập thực hành không ạ?'
    ]
  },
  'TB-BAG-156': {
    pos: [
      'Balo đựng vừa khít laptop 15.6 inch kèm sạc, sổ sách và bình nước mà form vẫn cực kỳ gọn gàng! Ngăn chống sốc lót đệm dày dặn siêu yên tâm.',
      'Quai đeo bản to êm vai, mặt lưng có đệm lưới thoáng khí đeo đi làm cả ngày không bị đau lưng hay bí mồ hôi. Vải chống thấm nước đi mưa nhỏ vô tư!',
      'Khóa kéo trơn tru, cổng sạc USB bên hông hoạt động tốt rất tiện khi đi công tác. Giao hàng nhanh đóng gói sạch sẽ.'
    ],
    mild: [
      'Balo nhiều ngăn thông minh, vải đẹp nhưng ngăn bên hông đựng bình nước hơi ôm, bình 900ml nhét vào hơi chật.',
      'Chất lượng balo rất ổn so với giá, chỉ tiếc cổng USB bên hông chỉ là đầu nối cần tự cắm sạc dự phòng bên trong nhé.'
    ],
    neu: [
      'Balo dùng đi học đi làm hàng ngày ổn, kiểu dáng công sở tối giản nhưng đường chỉ ở quai xách tay nhìn chưa quá dày.',
      'Chống thấm nước mưa phùn ổn, mưa rào lớn vẫn nên trùm áo mưa cho an toàn laptop.'
    ],
    neg2: [
      'Khóa kéo ngăn chính hơi bị rít ở góc cua, dây cáp USB nối bên trong balo bị lỏng chập chờn.',
      'Đặt balo màu xám đậm mà shop gửi nhầm màu đen, nhắn xin đổi hàng phản hồi hơi lâu.'
    ],
    neg1: [
      'Balo mới đeo laptop đi làm được 4 ngày đã đứt bung đường chỉ nối quai đeo vai! Suýt nữa rơi vỡ cả máy tính, quá tệ!',
      'Ngăn chống sốc mỏng dính không hề có lớp mút bảo vệ đáy balo như hình quảng cáo! Yêu cầu trả hàng hoàn tiền.'
    ],
    qa: [
      'Balo 15.6 inch này có đựng vừa laptop gaming dày 16 inch và có đai gài vào cần kéo vali không shop ơi?'
    ]
  },
  'TB-NTB-A5': {
    pos: [
      'Bộ 5 cuốn sổ tay bìa da A5 đẹp xuất sắc! Giấy kem 100gsm dày mịn viết bút gel hay bút máy đều không hề bị thấm lem sang mặt sau.',
      'Bìa da PU mềm êm tay, gáy may chỉ mở phẳng 180 độ viết cực kỳ thoải mái, có dây chun cài và dây đánh dấu trang lịch sự.',
      'Mua combo 5 cuốn dùng cho cả team văn phòng giá siêu tiết kiệm. Đóng gói chống sốc kỹ, không cuốn nào bị cong mép!'
    ],
    mild: [
      'Chất giấy đẹp, viết rất êm tay không lóa mắt nhưng 5 cuốn trong combo toàn tông màu trầm, giá có thêm màu pastel thì xinh hơn.',
      'Sổ đẹp đáng tiền, nhưng bìa da mới mở có mùi da nhẹ khoảng 2 ngày là bay hết.'
    ],
    neu: [
      'Giấy 100gsm viết bút bi và bút gel rất ổn, còn vẽ màu nước hoặc bút highlight quá đậm thì vẫn hơi hằn nhẹ mặt sau.',
      'Kích thước chuẩn A5 gọn nhẹ dễ bỏ túi xách, chất lượng đúng tầm giá.'
    ],
    neg2: [
      'Trong bộ 5 cuốn có 1 cuốn bị trầy xước bìa da phía trước và hơi móp gáy do đóng gói chưa đủ dày.',
      'Dây chun cài sổ hơi lỏng và đặt kẻ ngang mà shop giao nhầm sang giấy chấm dot.'
    ],
    neg1: [
      'Đặt combo 5 sổ tay mà mở hộp ra chỉ có đúng 3 cuốn!! Nhắn tin khiếu nại gửi video bóc hàng mà shop trả lời rất chậm.',
      'Giấy mỏng dính chứ không phải 100gsm như mô tả, viết bút mực thấm ướt nhèm sang trang sau không ghi chép nổi!'
    ],
    qa: [
      'Combo 5 sổ tay A5 này ruột giấy kẻ ngang, chấm dot hay giấy trơn ạ? Shop có cho chọn màu bìa không?'
    ]
  },
  'TB-PEN-12': {
    pos: [
      'Hộp 12 cây bút gel ngòi 0.5mm viết trơn mượt cực kỳ, mực ra đều không bị đứt nét và khô rất nhanh không sợ quệt tay bị lem!',
      'Thân bút có đệm cao su cầm êm tay viết bài lâu không bị đau ngón, màu mực đen đậm nét nhìn chữ viết gọn đẹp hẳn.',
      'Mua nguyên hộp 12 cây giá quá rẻ dùng cả học kỳ. Đóng gói cẩn thận có hộp nhựa gọn gàng, giao hàng nhanh.'
    ],
    mild: [
      'Bút viết rất êm và khô nhanh, nhưng ống mực dùng viết nhiều thấy hơi nhanh hết hơn bút bi thường một chút.',
      'Ngòi 0.5mm viết nét thanh đẹp, chỉ tiếc hộp giấy đựng 12 cây bị móp nhẹ khi vận chuyển.'
    ],
    neu: [
      'Chất lượng bút ổn áp cho học sinh sinh viên và dân văn phòng, bấm ngòi nhẹ tay không bị kẹt.',
      'Mực đen ra đều bình thường, viết trên giấy bóng thì vẫn cần đợi 2-3 giây cho khô hẳn.'
    ],
    neg2: [
      'Trong hộp 12 cây bút thì có 3 cây bị tắc mực viết bị đứt nét dù đã thử gạch nhiều lần, mong shop kiểm kỹ hơn.',
      'Đặt hộp bút mực xanh mà shop giao nhầm cả hộp mực đen, không đúng nhu cầu ghi chép của mình.'
    ],
    neg1: [
      'Bút chảy mực lem nhem đầy ngòi và dây bẩn hết cả tay ngay khi mới tháo nút bảo vệ! Hơn nửa hộp bị lỗi, quá tệ!',
      'Hộp bút bị vỡ nát khi giao tới và thiếu mất 2 cây bên trong! Yêu cầu hoàn tiền.'
    ],
    qa: [
      'Bút gel 0.5mm này shop có bán ruột mực thay thế riêng không ạ, hay hết mực là thay cây mới luôn?'
    ]
  },

  // === SHOP 8: VitaHealth Official ===
  'VH-WHEY-2L': {
    pos: [
      'Whey Protein Isolate vị Socola cực kỳ dễ uống, thơm ngon không bị ngọt gắt hay lợ cổ! Lắc nhẹ 10 giây là tan mịn hoàn toàn không vón cục.',
      'Hàng nhập khẩu chính hãng có đầy đủ tem phụ tiếng Việt và mã cào check xác thực, date xa tận 2028. Uống rất mát bụng không bị nổi mụn hay đầy hơi!',
      'Shop đóng gói hũ 2.27kg siêu chắc chắn bọc xốp kín mít, giao hàng nhanh và tư vấn lịch uống tăng cơ cực có tâm.'
    ],
    mild: [
      'Vị socola ngon, dễ tiêu hóa và phục hồi cơ tốt sau buổi tập, nhưng giá đợt này hơi nhích lên nhẹ so với tháng trước.',
      'Bột mịn dễ hòa tan, chỉ có cái muỗng đong bị chìm sâu dưới đáy hũ phải lấy đũa khều lên mới thấy.'
    ],
    neu: [
      'Vị socola pha với nước lọc hơi nhạt nhẹ, pha thêm sữa tươi không đường thì ngon hơn hẳn. Giao hàng đúng hẹn.',
      'Mới uống được 1 tuần thấy dễ tiêu không đau bụng, hiệu quả tăng cơ cần kết hợp tập đều thêm 1-2 tháng nữa.'
    ],
    neg2: [
      'Hũ Whey bị móp nặng phần thân và rách nhẹ màng seal nắp ngoài do vận chuyển quăng quật, may bên trong chưa đổ bột.',
      'Đặt vị Socola mà shop giao nhầm vị Vani, nhắn tin đổi lại hơi mất thời gian.'
    ],
    neg1: [
      'Mở nắp hũ Whey ra bột bị vón cục cứng lại như bị ẩm và có mùi hơi khét lạ! Không dám uống, yêu cầu hoàn tiền ngay!',
      'Không có tem chống hàng giả hay mã QR check chính hãng như cam kết trong mô tả! Nghi ngờ nguồn gốc, đề nghị trả hàng.'
    ],
    qa: [
      'Shop ơi Whey Isolate này có loại bỏ hoàn toàn lactose chưa ạ? Mình uống sữa tươi hay bị đau bụng thì dùng loại này có sao không?'
    ]
  },
  'VH-OMG-180': {
    pos: [
      'Viên dầu cá Omega-3 trong veo, kích thước vừa phải dễ nuốt và đặc biệt không bị mùi tanh ợ hơi sau khi uống! Hộp 180 viên dùng cả nhà 3 tháng siêu kinh tế.',
      'Hàng chuẩn VitaHealth chính hãng có tem niêm phong nắp kỹ càng, date mới 2028. Mình làm văn phòng nhìn máy tính nhiều uống 1 tháng thấy đỡ khô mỏi mắt hẳn.',
      'Giao hàng nhanh, đóng gói hộp carton chống sốc tốt. Nhân viên tư vấn liều dùng rõ ràng nhiệt tình.'
    ],
    mild: [
      'Viên uống không tanh, chất lượng tốt nhưng kích thước viên nang 1000mg hơi to một chút với người khó nuốt thuốc.',
      'Hàng chính hãng date xa, mỗi tội đơn vị vận chuyển giao hơi chậm mất 4 ngày.'
    ],
    neu: [
      'Mới uống Omega-3 được 2 tuần nên chưa thấy thay đổi rõ rệt, được cái dễ uống không bị khó chịu dạ dày.',
      'Đóng gói chắc chắn, hàm lượng EPA/DHA tiêu chuẩn, giá hợp lý cho hộp 180 viên.'
    ],
    neg2: [
      'Viên dầu cá bên trong lọ hơi bị dính nhẹ vào nhau do thời tiết nóng khi vận chuyển, phải lắc mạnh mới tách ra.',
      'Lọ bị giao cận date còn khoảng 6 tháng, với hộp lớn 180 viên uống 1 người sợ hơi sát hạn.'
    ],
    neg1: [
      'Mở hộp ra mấy viên dầu cá bị vỡ chảy dầu tanh nồng nặc ướt hết cả lọ! Bảo quản và vận chuyển quá tệ, đòi hoàn tiền!',
      'Nắp seal giấy bên trong bị rách sẵn như hàng đã mở trước đó! Thực phẩm chức năng uống vào người mà thế này không chấp nhận được.'
    ],
    qa: [
      'Viên Omega-3 1000mg này mỗi ngày uống mấy viên và nên uống ngay sau bữa ăn sáng hay tối để hấp thụ tốt nhất ạ?'
    ]
  },
  'VH-MAT-8MM': {
    pos: [
      'Thảm tập Yoga TPE dày 8mm êm gối và khuỷu tay cực kỳ, tập các động tác plank hay quỳ gối không hề bị đau! Độ bám sàn siêu chắc, đổ mồ hôi vẫn không trượt.',
      'Hoàn toàn không có mùi nhựa hắc khó chịu như mấy loại thảm PVC rẻ tiền. Tặng kèm dây đeo và túi lưới mang đi phòng tập cực tiện!',
      'Màu tím pastel 2 lớp xinh xắn, đường định tuyến in rõ nét giúp căn chỉnh tư thế chuẩn hơn. Giao hàng siêu nhanh!'
    ],
    mild: [
      'Thảm dày êm và bám tốt lắm, chỉ có điều độ dày 8mm nên cuộn lại hơi to một chút khi đeo sau xe máy.',
      'Chất liệu TPE mềm đẹp, không mùi, nhưng túi lưới tặng kèm dây rút hơi mỏng cần kéo nhẹ tay.'
    ],
    neu: [
      'Thảm tập tại nhà rất ổn, độ đàn hồi vừa phải nhưng nếu tập bài bật nhảy cường độ cao mang giày thì dễ để lại vết hằn móng.',
      'Kích thước tiêu chuẩn rộng rãi, giao đúng màu đã chọn, thời gian giao hàng bình thường.'
    ],
    neg2: [
      'Mép thảm có một vết rách nhỏ khoảng 2cm và bị hằn nếp gấp do vận chuyển đè vật nặng lên.',
      'Đặt màu xanh mint mà shop giao nhầm màu hồng, nhắn shop hỗ trợ đổi mà phản hồi chậm quá.'
    ],
    neg1: [
      'Thảm cực kỳ trơn khi tay ra mồ hôi nhẹ, tập tư thế chó úp mặt trượt dài suýt chấn thương cổ tay! Không giống quảng cáo chống trượt!',
      'Mùi hóa chất hắc nồng nặc và bề mặt thảm bị bong tróc mủn cao su ngay tuần đầu tập! Yêu cầu hoàn hàng hoàn tiền.'
    ],
    qa: [
      'Thảm TPE 8mm này có đường kẻ định tuyến in trên mặt thảm không shop? Cách vệ sinh thảm thế nào để không bị mất độ bám ạ?'
    ]
  },
  'VH-SHK-700': {
    pos: [
      'Bình lắc thể thao nhựa Tritan trong suốt dày dặn, không có mùi nhựa mới an toàn không BPA! Quả cầu lò xo inox đánh tan bột Whey siêu nhanh không vón cục.',
      'Nắp bật đóng rất chặt kêu tách một cái là yên tâm bỏ vào túi gym không bao giờ lo rỉ nước! Vạch chia ml in rõ ràng dễ đong nước.',
      'Thiết kế thể thao gọn đẹp có quai xách tiện lợi, dễ tháo rửa tận đáy bình. Giao hàng siêu nhanh!'
    ],
    mild: [
      'Bình lắc kín nước, đánh tan bột rất tốt nhưng nắp bật lúc mới mua hơi cứng tay một chút, dùng vài hôm là trơn.',
      'Chất nhựa Tritan đẹp và bền, mỗi tội không có ngăn rời đựng bột dự phòng ở đáy bình.'
    ],
    neu: [
      'Bình 700ml dùng pha Whey và BCAA hàng ngày ổn, nhưng vạch chia ml in ngoài thân bình rửa nhiều hơi sợ mờ.',
      'Lò xo lắc hoạt động tốt nhưng khi lắc mạnh tiếng hơi kêu lạch cạch một chút.'
    ],
    neg2: [
      'Nhận bình lắc bị thiếu mất quả cầu lò xo inox bên trong! Nhắn shop gửi bù mà chờ 3 ngày chưa thấy phản hồi.',
      'Thân bình có nhiều vết xước dăm bên ngoài vì đóng gói không bọc túi chống sốc.'
    ],
    neg1: [
      'Bình lắc bị rỉ nước tùm lum ở phần ren vặn nắp dù đã siết hết cỡ! Lắc Whey bắn ướt hết cả quần áo và túi tập, quá tệ!',
      'Vừa đánh rơi nhẹ từ ghế xuống mà đáy bình nhựa đã nứt toác vỡ nước luôn! Không bền như quảng cáo nhựa Tritan.'
    ],
    qa: [
      'Bình lắc Tritan 700ml này có chịu được nước nóng khoảng 80 độ để pha trà ấm không shop ơi?'
    ]
  },

  // === SHOP 9: TrendyTok Fashion ===
  'TT-DRS-09': {
    pos: [
      'Váy babydoll vải đũi mát rượi mặc mùa hè cực kỳ dễ chịu! Thiết kế cổ vuông tay phồng che khuyết điểm bắp tay và vòng 2 siêu đỉnh, lên dáng tiểu thư xinh xỉu.',
      'Đường may cẩn thận, có lớp lót bên trong nên không sợ mỏng lộ. Săn live TikTok Shop được áp voucher giá quá hời, giao hàng nhanh!',
      'Mình cao 1m58 nặng 49kg mặc size M vừa in, đi biển chụp ảnh lên hình cực nổi bật. Chắc chắn sẽ mua thêm màu trắng!'
    ],
    mild: [
      'Váy xinh lắm, vải đũi mềm mát nhưng chất đũi tự nhiên giặt xong hơi nhăn nhẹ, là hơi 1 phút là phẳng đẹp ngay.',
      'Form váy dễ thương, tôn dáng nhưng phần chun ở tay phồng hơi ôm nhẹ nếu bạn nào bắp tay đầy đặn.'
    ],
    neu: [
      'Váy mặc đi chơi chụp ảnh rất hợp, nhưng với bạn cao trên 1m68 thì chiều dài váy sẽ hơi ngắn trên gối khá nhiều.',
      'Chất vải mỏng mát hợp mùa hè, đường chỉ ở lai váy bình thường không quá xuất sắc.'
    ],
    neg2: [
      'Đặt váy màu kem size S mà shop giao nhầm màu xanh size L rộng thùng thình! Nhắn đổi hàng trên TikTok shop trả lời lâu quá.',
      'Váy bị thiếu lớp lót ở phần thân dưới nên ra nắng nhìn hơi xuyên thấu, phải tự mặc thêm váy lót trong.'
    ],
    neg1: [
      'Hàng nhận về khác xa hoàn toàn trên livestream! Vải thô cứng nhăn nhúm, đường may xô lệch bung chỉ tùm lum không mặc nổi!',
      'Cổ vuông khoét quá rộng bị trễ vai liên tục và có vết ố vàng ở ngực váy! Yêu cầu trả hàng hoàn tiền ngay!'
    ],
    qa: [
      'Shop ơi váy babydoll này có lớp lót bên trong không ạ? Cao 1m62 nặng 55kg mặc size M hay L cho thoải mái?'
    ]
  },
  'TT-BAG-CRB': {
    pos: [
      'Túi đeo chéo da PU mềm mịn bất ngờ, cầm rất êm tay không bị cứng đơ! Phối dây xích mạ vàng sáng bóng kiểu Hàn Quốc nhìn sang cực kỳ.',
      'Bên trong túi rộng vừa điện thoại Pro Max, ví nhỏ, son phấn và chìa khóa đi cafe hẹn hò quá xinh. Đóng gói có túi vải chống bụi rất xịn!',
      'Giá sinh viên mà chất lượng nhìn như túi tiền triệu, giao hàng nhanh đúng màu be mình thích!'
    ],
    mild: [
      'Túi đẹp, dây xích sáng bóng nhưng phần dây xích không có đệm da ở vai nên đựng đồ nặng đeo lâu hơi cấn vai một chút.',
      'Form túi đứng dáng rất xinh, mới mở hộp hơi có mùi da mới nhẹ nhưng để thoáng 1 hôm là hết.'
    ],
    neu: [
      'Túi đựng được đồ cơ bản đi chơi thôi chứ không bỏ vừa sổ tay hay dù gấp nhỏ. Giá này khá ổn áp.',
      'Khóa nam châm đóng mở tiện nhưng nếu nhét nhiều đồ quá thì nắp túi hơi khó hút chặt.'
    ],
    neg2: [
      'Dây xích đeo túi có vài mắt bị xỉn màu nhẹ và phần mép keo dán viền da hơi lem một chút.',
      'Đóng gói chỉ cho vào túi nilon không nhồi giấy giữ form làm túi bị móp gãy nếp ở mặt trước.'
    ],
    neg1: [
      'Mới đeo đi chơi buổi đầu tiên móc khóa dây xích đã bung gãy rơi cả túi xuống đường! Chất lượng quá kém, yêu cầu hoàn tiền!',
      'Da túi bị bong tróc sờn góc sẵn ngay khi mở hàng và giao sai hoàn toàn màu đen thay vì trắng kem!'
    ],
    qa: [
      'Túi đeo chéo này dây xích có tháo rời ra để cầm tay đi tiệc được không shop ơi? Đựng vừa iPhone 15 Pro Max không ạ?'
    ]
  },
  'TT-SNK-05': {
    pos: [
      'Giày sneaker đế độn 4cm giúp hack dáng đỉnh thật sự mà đi lại nhẹ tênh không hề bị nặng chân! Đệm lót êm, đi bộ cả buổi đi học đi chơi không đau gót.',
      'Lưới thoáng khí không bị bí mùi chân, phối màu trẻ trung cực dễ mix với quần jean hay váy. Form giày chuẩn size bảng đo shop tư vấn!',
      'Đóng gói trong hộp giày cứng đẹp không bị móp, tặng kèm thêm 1 đôi tất xinh xắn. Giao hàng siêu tốc!'
    ],
    mild: [
      'Giày đẹp, êm chân và tôn chiều cao tốt nhưng form mũi giày hơi ôm ngang, ai chân bè nên tăng lên 1 size cho thoải mái nhé.',
      'Chất lượng giày rất ổn trong tầm giá, chỉ có dây giày đi kèm hơi dài phải thắt 2 vòng.'
    ],
    neu: [
      'Đi chơi đi học bình thường rất êm, còn chạy bộ thể thao cường độ cao thì đế độn 4cm hơi cao nên không phù hợp lắm.',
      'Giày nhẹ đẹp, phần viền đế trắng đi ngoài đường hơi dễ bám bẩn cần lau thường xuyên.'
    ],
    neg2: [
      'Mũi giày có vết keo thừa lem ra phần vải lưới nhìn hơi mất thẩm mỹ, giao hàng chậm hơn dự kiến 2 ngày.',
      'Đặt size 38 mà shop giao nhầm size 37 chật cứng mũi chân, nhắn tin đổi size chờ shop duyệt lâu quá.'
    ],
    neg1: [
      'Giày mới đi được 3 ngày đã bị bong keo hở hẳn phần mũi đế! Mùi keo công nghiệp nồng nặc, phí tiền quá thất vọng!',
      'Đế giày cứng như đá đi nửa tiếng đã trầy xước phồng rộp cả hai gót chân! Không giống quảng cáo siêu nhẹ êm ái chút nào.'
    ],
    qa: [
      'Shop ơi chân mình dài 23.5cm hơi bè ngang thì đi giày sneaker này size 37 hay 38 ạ? Đổi size có được hỗ trợ không?'
    ]
  },
  'TT-GLS-UV': {
    pos: [
      'Kính mát gọng kim loại mảnh đeo lên nhẹ tênh không bị hằn sống mũi! Tròng kính chống chói tia UV400 đi nắng trưa cực dịu mắt, chụp ảnh sống ảo siêu sang.',
      'Tặng kèm hộp cứng đựng kính và khăn lau microfiber đầy đủ. Form mắt kính hợp mặt tròn lẫn mặt vuông, đeo vào mặt thon gọn hẳn!',
      'Giá hạt dẻ mà hoàn thiện khớp nối chắc chắn không bị lỏng lẻo. Giao hàng nhanh đóng gói chống sốc cực kỹ.'
    ],
    mild: [
      'Kính đẹp, đeo mát mắt và sang nhưng gọng kim loại mảnh nên cần cất vào hộp cứng kẻo ngồi đè lên dễ cong.',
      'Màu tròng trà đeo đi nắng rất đẹp, chỉ tiếc phần ve mũi silicon lúc mới đeo cần chỉnh nhẹ cho vừa sống mũi.'
    ],
    neu: [
      'Kính dùng đi nắng và phối phụ kiện chụp ảnh ổn, mức độ chống chói ở mức vừa phải so với kính phân cực cao cấp.',
      'Thiết kế xinh, trọng lượng nhẹ, giao hàng đúng hẹn không có vấn đề gì.'
    ],
    neg2: [
      'Một bên càng kính hơi bị lệch nhẹ khi đặt lên mặt bàn và tròng kính có vết xước mờ nhỏ.',
      'Hộp đựng kính đi kèm bị móp góc và giao nhầm màu gọng bạc thay vì gọng vàng hồng.'
    ],
    neg1: [
      'Đeo kính lên nhìn bị méo hình và chóng mặt nhức mắt kinh khủng, cảm giác tròng nhựa kém chất lượng không hề chống UV400! Đòi hoàn tiền!',
      'Kính nhận về bị gãy rời hẳn càng kính bên phải do đóng gói sơ sài! Quá thất vọng.'
    ],
    qa: [
      'Kính mát này có thể mang ra tiệm cắt thay tròng cận râm vào gọng kim loại này được không shop?'
    ]
  },

  // === SHOP 10: KidoCare Baby Shop ===
  'KC-DPR-L54': {
    pos: [
      'Tã quần KidoCare siêu mỏng nhẹ mà thấm hút đỉnh thật sự! Bé nhà mình mặc xuyên đêm 10 tiếng sáng dậy sờ bề mặt vẫn khô ráo không hề bị tràn hay hăm da.',
      'Lưng thun co giãn mềm mại không để lại vết lằn đỏ trên bụng bé, có vạch báo đầy tã và miếng băng dính cuộn gọn sau khi dùng rất tiện lợi!',
      'Mua bịch 54 miếng săn sale TikTok giá quá tốt, hàng chính hãng date mới tinh. Giao hàng siêu nhanh cho mẹ kịp dùng!'
    ],
    mild: [
      'Tã thấm hút rất tốt, mỏng thoáng không gây bí mông bé, nhưng form tã hơi nhỏ nhẹ so với các hãng Nhật nên mẹ cân nhắc tăng 1 size cho bé đùi to nhé.',
      'Chất lượng tã 5 sao luôn, chỉ tiếc đơn vị giao hàng làm rách nhẹ lớp túi bọc ngoài của bịch bỉm.'
    ],
    neu: [
      'Ban ngày dùng tã này rất thoáng và kinh tế, còn ban đêm bé nào tè nhiều quá thì khoảng 7-8 tiếng mẹ nên thay 1 lần.',
      'Độ thấm hút ổn áp trong tầm giá, bề mặt mềm bình thường không có mùi thơm hóa học.'
    ],
    neg2: [
      'Đặt tã quần size L cho bé 11kg mà shop giao nhầm size M làm bé mặc bị chật đùi! Đợi shop hỗ trợ đổi size lâu quá.',
      'Một vài miếng tã trong bịch có đường xé hông hơi khó xé và bị dính nhẹ chun lưng.'
    ],
    neg1: [
      'Tã bị vón cục và tràn ngược ra ngoài chỉ sau 2 tiếng bé ngủ làm ướt hết ga nệm! Bé mặc 2 ngày bị đỏ hăm mông, không dám dùng tiếp!',
      'Bịch tã bị rách thủng sẵn một lỗ to bụi bẩn bám vào bên trong! Đồ cho trẻ nhỏ mà đóng gói cẩu thả quá, yêu cầu hoàn tiền!'
    ],
    qa: [
      'Bé nhà mình 10.5kg nhưng bụng và đùi hơi bụ bẫm thì mặc tã quần KidoCare size L hay nhảy lên XL cho thoải mái ạ?'
    ]
  },
  'KC-BTL-PPSU': {
    pos: [
      'Bình sữa nhựa PPSU chịu nhiệt tốt, tiệt trùng máy UV và nước sôi thoải mái không bị ố vàng hay mùi nhựa! Núm ti siêu mềm mô phỏng ti mẹ nên bé hợp tác bú ngay lần đầu.',
      'Hệ thống van thông khí chống đầy hơi hoạt động rất hiệu quả, bé bú xong ít bị nôn trớ hơn hẳn bình cũ! Cổ rộng pha sữa và cọ rửa cực kỳ dễ.',
      'Hàng chính hãng KidoCare có tem phụ đầy đủ, đóng gói bọc chống sốc cẩn thận. Giao hàng nhanh đúng hẹn!'
    ],
    mild: [
      'Bình đẹp, nhẹ, núm ti mềm bé rất thích, nhưng vạch chia ml in màu hơi nhạt khi pha sữa ban đêm trong phòng ánh sáng yếu hơi khó nhìn.',
      'Chất lượng bình PPSU rất tốt, chỉ tiếc shop chưa tặng kèm tay cầm hoặc ống hút tập uống.'
    ],
    neu: [
      'Bình dùng ổn, van chống sặc tốt nhưng núm ti đi kèm bình 240ml là size M, bé sơ sinh dưới 3 tháng mẹ nên mua thêm núm size S lắp vào nhé.',
      'Nhựa PPSU màu vàng mật ong đẹp, cổ rộng dễ vệ sinh, giá ở mức trung bình.'
    ],
    neg2: [
      'Đặt bình sữa 240ml màu xanh mà shop giao nhầm màu hồng, hộp giấy đựng bình bị móp méo không nguyên vẹn.',
      'Núm ti hơi chảy sữa nhanh một chút với bé 4 tháng, nhắn shop tư vấn đổi size núm phản hồi khá chậm.'
    ],
    neg1: [
      'Bình sữa nhận về bị nứt một đường ở cổ vặn làm rỉ sữa chảy ướt hết áo bé khi bú! Núm ti có mùi silicon lạ rất khó chịu, yêu cầu hoàn tiền!',
      'Nắp đậy bình lỏng lẻo không khớp ren, đồ dùng cho trẻ sơ sinh mà chất lượng kém thế này không thể chấp nhận được!'
    ],
    qa: [
      'Bình sữa PPSU cổ rộng 240ml này có lắp vừa núm ti Pigeon cổ rộng không shop? Bình chịu nhiệt tiệt trùng tối đa bao nhiêu độ ạ?'
    ]
  },
  'KC-TOY-WOD': {
    pos: [
      'Bộ đồ chơi xếp hình gỗ Montessori 100 chi tiết quá xuất sắc! Các khối gỗ tự nhiên mài nhẵn mịn bo tròn góc không hề có dằm xước, màu sơn gốc nước an toàn không mùi.',
      'Bé nhà mình 3 tuổi mê mẩn ngồi xếp lâu đài, cầu đường và học nhận biết màu sắc chữ số cả buổi quên luôn iPad! Rất đáng mua phát triển tư duy cho con.',
      'Đi kèm thùng đựng có nắp phân loại hình khối giúp bé rèn thói quen tự dọn đồ chơi sau khi chơi. Đóng gói chắc chắn giao hàng cực nhanh!'
    ],
    mild: [
      'Đồ chơi gỗ đẹp, màu sắc tươi sáng bé cực thích nhưng hộp đựng bằng giấy cứng hơi mỏng nên bị rách nhẹ góc khi shipper giao tới.',
      'Các khối gỗ mài nhẵn mịn an toàn, chỉ tiếc túi vải rút đựng đi kèm hơi nhỏ xếp đủ 100 chi tiết hơi chật.'
    ],
    neu: [
      'Bộ xếp hình chơi ổn cho bé 2-5 tuổi, kích thước một số khối hình trụ hơi nhỏ nên bé dưới 2 tuổi cần bố mẹ chơi cùng tránh ngậm.',
      'Gỗ nhẹ an toàn không lo đau khi rơi vào chân bé, màu sơn ở mức khá đẹp đúng tầm giá.'
    ],
    neg2: [
      'Đếm kỹ bộ đồ chơi bị thiếu mất 4 khối gỗ tam giác so với 100 chi tiết và có 2 khối sơn bị lem màu nhẹ.',
      'Vài chi tiết gỗ cạnh mài chưa thật sự láng mịn, mẹ phải lấy giấy nhám chà sơ lại trước khi đưa bé chơi.'
    ],
    neg1: [
      'Khối gỗ bị nứt tách và còn rất nhiều dằm gỗ sắc nhọn cực kỳ nguy hiểm cho tay trẻ nhỏ! Sơn có mùi hóa chất hắc, yêu cầu hoàn hàng hoàn tiền!',
      'Giao thiếu hẳn sách hướng dẫn xếp mẫu và thùng đựng bị vỡ nát khi nhận hàng! Quá thất vọng với shop.'
    ],
    qa: [
      'Bộ đồ chơi xếp hình gỗ Montessori 100 chi tiết này bé 18 tháng chơi được chưa shop? Sơn phủ có an toàn nếu bé lỡ gặm không ạ?'
    ]
  },
  'KC-WIP-100': {
    pos: [
      'Khăn ướt không mùi nước tinh khiết siêu mềm mịn, giấy dày dai không hề bị xơ bông hay rách khi lau cho bé! Lau da trẻ sơ sinh không gây đỏ rát hay nhờn dính.',
      'Mua combo 6 gói dùng tiết kiệm hẳn, mỗi gói có nắp bật nhựa cứng giúp giữ ẩm cực tốt không sợ khô khăn. Date mới tận 2028!',
      'Giao hàng nhanh đóng thùng carton gọn gàng không bị bẹp gói nào. Mẹ bỉm dùng đến combo thứ 4 rồi vẫn rất ưng!'
    ],
    mild: [
      'Khăn mềm, không mùi an toàn cho bé nhưng độ ẩm ở mức vừa phải, ai thích khăn thật ướt có thể cảm thấy hơi ráo nhẹ.',
      'Chất lượng giấy rất ổn, nắp bật chắc chắn, chỉ tiếc khi rút nhanh thỉnh thoảng bị dính liền 2 tờ theo nhau.'
    ],
    neu: [
      'Khăn ướt dùng lau tay miệng và vệ sinh hàng ngày ổn, kích thước tờ khăn hơi nhỏ hơn loại cao cấp một chút nhưng giá rẻ hơn nhiều.',
      'Không mùi hương liệu dịu nhẹ, đóng gói bình thường giao hàng đúng hẹn.'
    ],
    neg2: [
      'Trong combo 6 gói có 1 gói bị hở nắp nhựa làm mấy tờ trên cùng hơi bị khô nước.',
      'Giấy rút hay bị dính chùm 3-4 tờ một lúc khá bất tiện khi mẹ đang một tay bế bé thay tã.'
    ],
    neg1: [
      'Khăn ướt bị khô queo gần như không còn ẩm và có mùi chua lạ như bị để kho nóng quá lâu! Không dám lau cho trẻ sơ sinh, đòi hoàn tiền!',
      'Đặt combo 6 gói mà mở thùng ra chỉ có 4 gói!! Nhắn tin khiếu nại shop không chịu kiểm tra camera đóng hàng.'
    ],
    qa: [
      'Khăn ướt KidoCare này có chứa cồn hay paraben không shop? Mỗi gói gồm bao nhiêu tờ và hạn sử dụng tới tháng mấy ạ?'
    ]
  }
};

const spamComments = [
  'Nhận xu thôi nha mọi người, hình ảnh và video chỉ mang tính chất nhận xu hihi',
  'Ok ok ok ok ok giao hang nhanh nhan xu',
  'Chưa dùng thử nhưng cứ đánh giá 5 sao lấy xu trước đã ạ',
  'Hàng đẹp lắm ạ (đánh giá mang tính chất nhận xu)'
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

const resetSeededReviews = process.argv.includes('--reset-seeded-reviews');
const positionalArgs = process.argv.slice(2).filter((a) => !a.startsWith('--'));

// Build SQL
const lines = [];
lines.push('SET NOCOUNT ON;');
lines.push('SET XACT_ABORT ON;');
lines.push('GO');

if (resetSeededReviews) {
  lines.push(`
-- Reset previously seeded reviews (PlatformReviewId LIKE 'SEED_%') & dependent records
DECLARE @SeededReviewIds TABLE (Id UNIQUEIDENTIFIER PRIMARY KEY);
INSERT INTO @SeededReviewIds (Id)
SELECT Id FROM coresync.Reviews WHERE PlatformReviewId LIKE 'SEED_%';

DELETE FROM engagement.Notifications
WHERE ReferenceId IN (SELECT Id FROM @SeededReviewIds)
   OR ReferenceId IN (SELECT Id FROM engagement.Tickets WHERE ReviewId IN (SELECT Id FROM @SeededReviewIds))
   OR Type = 'NEGATIVE_SPIKE';

DELETE FROM engagement.TicketComments
WHERE TicketId IN (SELECT Id FROM engagement.Tickets WHERE ReviewId IN (SELECT Id FROM @SeededReviewIds));

DELETE FROM engagement.Tickets
WHERE ReviewId IN (SELECT Id FROM @SeededReviewIds);

DELETE FROM engagement.ReviewResponses
WHERE ReviewId IN (SELECT Id FROM @SeededReviewIds);

DELETE FROM inference.ReviewKeywords
WHERE ReviewId IN (SELECT Id FROM @SeededReviewIds);

DELETE FROM inference.ReviewAspects
WHERE ReviewId IN (SELECT Id FROM @SeededReviewIds);

DELETE FROM inference.ReviewAIAnalysis
WHERE ReviewId IN (SELECT Id FROM @SeededReviewIds);

DELETE FROM coresync.Reviews
WHERE Id IN (SELECT Id FROM @SeededReviewIds);

DELETE FROM messaging.OutboxMessages
WHERE EventType = 'HigenAbsa.SharedKernel.Events.ReviewCreatedIntegrationEvent';
GO
`);
}

const now = new Date();
const iso = (d) => d.toISOString();

// 1. Insert 9 new stores (idempotent check by Id)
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

// 5. Generate 360 diverse, 100% SKU-matched reviews (36 per shop, 9 per product) across last 30 days + Outbox events!
let totalReviews = 0;
const REVIEW_PER_PRODUCT = 9; // 40 products * 9 = 360 reviews!

for (let sIdx = 0; sIdx < storeMeta.length; sIdx++) {
  const s = storeMeta[sIdx];

  for (let pIdx = 0; pIdx < s.products.length; pIdx++) {
    const p = s.products[pIdx];
    const pool = productReviews[p.sku];
    if (!pool) {
      throw new Error(`Missing product-specific review pool for SKU: ${p.sku}`);
    }

    // Build a balanced, non-duplicate-heavy sequence of 9 reviews per product covering pos, mild, neu, neg2, neg1, and occasional qa/spam
    const slots = [
      { type: 'pos', idx: 0 },
      { type: 'pos', idx: 1 },
      { type: 'pos', idx: 2 },
      { type: 'mild', idx: 0 },
      { type: 'mild', idx: 1 },
      { type: 'neu', idx: 0 },
      { type: 'neg2', idx: 0 },
      { type: 'neg1', idx: 0 },
      { type: rand() < 0.55 ? 'qa' : (rand() < 0.5 ? 'neu' : (rand() < 0.65 ? 'neg2' : 'spam')), idx: 1 }
    ];

    for (let rIdx = 0; rIdx < REVIEW_PER_PRODUCT; rIdx++) {
      totalReviews++;
      const reviewId = makeGuid(`REV_${s.code}_${p.sku}_${rIdx + 1}`);
      const eventId = makeGuid(`EVT_REV_${s.code}_${p.sku}_V2_${rIdx + 1}`);
      const outboxId = makeGuid(`OUTBOX_${s.code}_${p.sku}_V2_${rIdx + 1}`);

      const slot = slots[rIdx];
      let rating = 5;
      let comment = '';
      if (slot.type === 'spam') {
        rating = pick([5, 5, 4]);
        comment = pick(spamComments);
      } else if (slot.type === 'qa') {
        rating = pick([5, 4, 3]);
        comment = pool.qa[slot.idx % pool.qa.length];
      } else if (slot.type === 'pos') {
        rating = 5;
        comment = pool.pos[slot.idx % pool.pos.length] + pick(extraClosingPhrasesPos);
      } else if (slot.type === 'mild') {
        rating = 4;
        comment = pool.mild[slot.idx % pool.mild.length];
      } else if (slot.type === 'neu') {
        rating = 3;
        comment = pool.neu[slot.idx % pool.neu.length];
      } else if (slot.type === 'neg2') {
        rating = 2;
        comment = pool.neg2[slot.idx % pool.neg2.length] + pick(extraClosingPhrasesNeg);
      } else {
        rating = 1;
        comment = pool.neg1[slot.idx % pool.neg1.length] + pick(extraClosingPhrasesNeg);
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
        offsetMinutes = randInt(10, 6 * 60);
      } else if (timeRoll < 0.40) {
        offsetMinutes = randInt(1 * 1440, 7 * 1440);
      } else {
        offsetMinutes = randInt(7 * 1440, 29 * 1440);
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
const outPath = path.resolve(positionalArgs[0] || path.join(__dirname, 'seed_multishop_dataset.sql'));
fs.writeFileSync(outPath, lines.join('\n'), 'utf8');
console.log(`Generated ${outPath}: ${storeMeta.length} stores, ${storeMeta.length * 4} products, ${storeMeta.length * 8} customers, ${totalReviews} SKU-matched reviews + outbox events (reset=${resetSeededReviews}).`);
