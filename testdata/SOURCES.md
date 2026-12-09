# مصادر صور الاختبار (Test data sources)

| المجلد | العدد | المصدر | الترخيص | ملاحظات |
|---|---|---|---|---|
| `faces/` | 48 صورة، 141 وجهاً | [WIDER FACE](http://shuoyang1213.me/WIDERFACE/) — جزء validation. Yang et al., *WIDER FACE: A Face Detection Benchmark*, CVPR 2016 | CC BY-NC-ND 4.0 | 3 صور عشوائية (seed=42) من كل فئة من 16 فئة لأماكن عامة. الصور **غير معدّلة**، للاستخدام الأكاديمي غير التجاري فقط |
| `plates/` | 45 صورة، 46 لوحة | [Vehicle Registration Plates](https://universe.roboflow.com/augmented-startups/vehicle-registration-plates-trudk) — Augmented Startups, Roboflow Universe (صور Open Images)، جزء test | CC BY 4.0 | 45 صورة عشوائية (seed=42) |
| `numbers/` | 30 صورة، 44 رقماً | بطاقات تجريبية **وهمية** صنعها البرنامج: `SmartDeID.exe --make-cards testdata/numbers 30` | AGPL-3.0 (جزء من المشروع) | كل الأسماء والأرقام عشوائية |

- صيغة ملفات الإجابات (`labels/*.txt`) هي صيغة YOLO: `class x_center y_center width height` (قيم بين 0 و 1).
- طريقة الاختيار والتحويل في [scripts/prepare_testdata.py](../scripts/prepare_testdata.py).
