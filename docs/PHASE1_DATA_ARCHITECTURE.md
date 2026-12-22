# Phase 1 — Kiến trúc Phân bổ Dữ liệu Neon (PostgreSQL) & Backblaze B2

## 1. Nguyên tắc phân bổ
- **Neon PostgreSQL (Pooled via PgBouncer):** Chỉ lưu dữ liệu có cấu trúc cần truy vấn nhanh, khóa ngoại, phân quyền và **bảng tổng hợp (rollups)** cho dashboard.
- **Backblaze B2 (Private Bucket + Presigned URL 5–15 phút):** Lưu toàn bộ file nhị phân lớn (`.xlsx`, `.docx`, `.pptx`, `.expractice`, PDF/CSV báo cáo), dữ liệu thô nén `JSONL.gz` sau thời gian lưu giữ nóng, và bản sao lưu `pg_dump`.
- **Backblaze B2 Public Bucket (tùy chọn gắn Cloudflare sau):** Chỉ lưu asset tĩnh công khai (`avatars/`, `exam-media/`), tuyệt đối không chứa bí mật hay bài làm học sinh.
- **Render RAM:** Trạng thái Live Quiz thời gian thực nằm trong RAM; chỉ ghi tổng kết vào Neon khi trận kết thúc.

## 2. Cấu trúc Object Key trên Backblaze B2
```text
{app}/{category}/{YYYY-MM}/{entity_id}/{filename}
```
Ví dụ:
- `excel/exams/2026-12/ex_mo210_01/package.json`
- `word/submissions/2026-12/att_9a8b7c/work.docx`
- `powerpoint/archives/2026-12/att_1b2c3d/checks.jsonl.gz`
- `backups/neon/2026-12-22.sql.gz`

## 3. Chính sách lưu giữ (Retention Policy) & B2 Lifecycle Rules
| Loại dữ liệu | Nơi lưu | Thời gian lưu nóng | Sau hết hạn |
|---|---|---|---|
| `users`, `classes`, `mos_objectives`, `user_objective_mastery`, `class_objective_stats`, `exam_stats` | Neon | Vĩnh viễn (đến khi user xóa tài khoản) | Xóa đồng bộ Neon + B2 khi user yêu cầu |
| `attempts` (tóm tắt điểm/thời gian) | Neon | Vĩnh viễn | Rất nhẹ (~350 B/dòng) |
| `task_results` (chi tiết từng câu) | Neon → B2 | **90 ngày** trên Neon | Chạy `scripts/archive_cold_data.py --days 90` nén `JSONL.gz` đẩy sang B2 |
| File chụp bài làm (`.xlsx/.docx/.pptx`) | B2 Private | **180 ngày** | B2 Lifecycle Rule tự xóa sau 180 ngày (giữ 365 ngày cho bài thi chính thức) |
| Báo cáo xuất tạm (`reports/*.pdf`, `*.csv`) | B2 Private | **7 ngày** | B2 Lifecycle Rule tự xóa sau 7 ngày |
| Backup Neon (`backups/neon/*.sql.gz`) | B2 Private | **30 ngày** | B2 Lifecycle Rule tự xóa sau 30 ngày |

## 4. Biến môi trường trên Render
- `DATABASE_POOLED_URL`: Chuỗi kết nối **Pooled (`-pooler`)** của Neon (dùng cho app FastAPI với `psycopg_pool`).
- `DATABASE_URL`: Chuỗi kết nối Direct của Neon (dùng cho `migrate.py` và `pg_dump`).
- `STORAGE_BACKEND=s3`, `S3_BUCKET`, `S3_ENDPOINT_URL`, `S3_REGION`, `S3_ACCESS_KEY_ID`, `S3_SECRET_ACCESS_KEY`.
- *(Tùy chọn)* `S3_PUBLIC_BUCKET`, `S3_PUBLIC_BASE_URL` (khi gắn Cloudflare CDN cho bucket public).
- `NEON_QUOTA_BYTES` (mặc định 1 GB), `B2_QUOTA_BYTES` (mặc định 10 GB) → theo dõi qua `GET /api/admin/ops/quota-status` (cảnh báo ở 75% và 90%).

## 5. Điểm nghẽn ở mốc 10.000 người dùng & Phương án
1. **Điểm nghẽn #1:** Neon Free `100 CU-hours/tháng` và `1 GB storage` (chạm trước ở ~2.000–3.000 người dùng hoạt động). **Phương án:** Chạy `archive_cold_data.py` định kỳ (60–90 ngày) + nâng Neon lên gói **Launch (~$19/tháng)**.
2. **Điểm nghẽn #2:** Render Free `512 MB RAM` khi nhiều học sinh nộp bài chấm `.NET CLI` song song. **Phương án:** Nâng Render lên **Starter ($7/tháng)** hoặc tách worker chấm nền.
3. **Backblaze B2:** Ở 10.000 users (~32 GB), chi phí chỉ khoảng **`$0.15/tháng`**; nếu egress vượt 3× thì gắn Cloudflare trước bucket public ($0 egress qua Bandwidth Alliance).
