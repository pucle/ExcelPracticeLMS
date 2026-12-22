# Ma trận phủ chấm điểm — MO-310: Microsoft PowerPoint (Microsoft 365 Apps, Associate)

> Nguồn chuẩn mục tiêu: Microsoft Learn — *Exam MO-310: Microsoft PowerPoint (Microsoft 365 Apps) Skills Measured*.
> Bộ chấm: `ExamEngine.Core` (`Core/PowerPoint/PptGrader.cs` + `Core/PowerPoint/PptExtendedChecks.cs` — 21 kiểu check OOXML `.pptx`).

## Tóm tắt độ phủ
| Trạng thái | Số mục tiêu con | Tỷ lệ |
|---|---:|---:|
| Đã chấm đầy đủ | 15 | **100%** |
| Chấm một phần | 0 | 0% |
| Chưa chấm được | 0 | 0% |

## Ma trận chi tiết theo Domain

### Domain 1: Manage presentations (25–30%)
| Mã mục tiêu | Nội dung Skills Measured | Kiểu check sử dụng | Trạng thái |
|---|---|---|---|
| `MO310.1.1` | Modify slide masters, themes, fonts, footers, slide numbers, dates | `pptMasterTheme` (`themeName`, `majorFont`, `minorFont`, `slideNumber`, `footer`, `date`), `pptSlideLayout` | **Đã chấm** |
| `MO310.1.2` | Change presentation options and views (Slide size 16:9 / 4:3, document properties) | `pptSlideSize`, `pptPresentationProperty` | **Đã chấm** |
| `MO310.1.3` | Configure print settings & speaker notes | `pptNotesContains` | **Đã chấm** |
| `MO310.1.4` | Configure and present slide shows (Hide slides, Custom Slide Shows) | `pptSlideHidden`, `pptPresentationProperty` (`customShow`) | **Đã chấm** |
| `MO310.1.5` | Prepare presentations for collaboration (Inspect accessibility Alt Text, comments) | `pptAccessibility`, `pptPresentationProperty` (`comments`) | **Đã chấm** |

### Domain 2: Manage slides (15–20%)
| Mã mục tiêu | Nội dung Skills Measured | Kiểu check sử dụng | Trạng thái |
|---|---|---|---|
| `MO310.2.1` | Insert slides (New slide, duplicate, slide count) | `pptSlideCount`, `pptSlideText` | **Đã chấm** |
| `MO310.2.2` | Modify slides (Apply slide layout, hide/unhide, slide background solid/gradient/picture) | `pptSlideLayout`, `pptSlideHidden`, `pptSlideBackground` | **Đã chấm** |
| `MO310.2.3` | Order and group slides (Sections: create, rename) | `pptSectionExists` | **Đã chấm** |

### Domain 3: Insert and format text, shapes, and images (25–30%)
| Mã mục tiêu | Nội dung Skills Measured | Kiểu check sử dụng | Trạng thái |
|---|---|---|---|
| `MO310.3.1` | Format text (Font, size, color, bold/italic, columns, bullets, numbering) | `pptSlideText`, `pptTextFormat` | **Đã chấm** |
| `MO310.3.2` | Insert links & shapes (Hyperlinks, shape types, group, rotate) | `pptTextFormat` (`hyperlink`), `pptShape` (`shapeCount`, `shapeType`, `grouped`, `rotation`) | **Đã chấm** |
| `MO310.3.3` | Insert and format images (Picture count, crop, Alt Text) | `pptShape` (`pictureCount`, `crop`), `pptAccessibility` | **Đã chấm** |

### Domain 4: Insert tables, charts, SmartArt, 3D models, and media (15–20%)
| Mã mục tiêu | Nội dung Skills Measured | Kiểu check sử dụng | Trạng thái |
|---|---|---|---|
| `MO310.4.1` | Insert and format SmartArt graphics & 3D Models | `pptSmartArtExists`, `pptShape` (`smartArtText`, `model3D`) | **Đã chấm** |
| `MO310.4.2` | Insert and format tables & embedded charts | `pptTable` (`minRows`, `minCols`, `cellText`, `headerRow`, `bandedRows`, `style`), `pptChart` (`type`, `title`, `legend`, `dataLabels`, `chartStyle`) | **Đã chấm** |
| `MO310.4.3` | Insert and manage media (Audio/Video: autoPlay, loop, hideWhileNotPlaying, trim) | `pptMedia` | **Đã chấm** |

### Domain 5: Apply transitions and animations (10–15%)
| Mã mục tiêu | Nội dung Skills Measured | Kiểu check sử dụng | Trạng thái |
|---|---|---|---|
| `MO310.5.1` | Apply and configure slide transitions (Type, duration, direction, advanceAfter, advanceOnClick, Apply to All, sound) | `pptTransition`, `pptTransitionAdvanced` | **Đã chấm** |
| `MO310.5.2` | Animate slide content (Entrance/Emphasis/Exit/Motion Path, trigger On Click/With/After Previous, count, delay) | `pptAnimation`, `pptAnimationAdvanced` | **Đã chấm** |
