"""
تحويل نماذج YOLO من صيغة PyTorch (.pt) إلى صيغة ONNX التي يقرأها برنامج C#.
Converts the three YOLO models to ONNX (end-to-end output: [1, 300, 6]).

الطالب لا يحتاج تشغيل هذا الملف: البرنامج يحمّل النماذج الجاهزة تلقائياً.
هو موجود فقط لتوضيح من أين جاءت النماذج وكيف تم تحويلها.

    pip install ultralytics onnx onnxslim
    python scripts/export_models.py

الناتج (يوضع داخل مجلد models):
    yolo26x.onnx          النموذج العام: يتعرف على 80 نوعاً (شخص، سيارة، حقيبة ...)
    yolo26m-face.onnx     نموذج الوجوه
    yolo11x-plate.onnx    نموذج لوحات السيارات
"""
import shutil
import urllib.request
from pathlib import Path

from ultralytics import YOLO

MODELS = Path(__file__).resolve().parent.parent / "models"
MODELS.mkdir(exist_ok=True)

SOURCES = {
    # النموذج العام: أحدث وأكبر نموذج من Ultralytics (YOLO26, January 2026)
    "yolo26x.pt": "https://github.com/ultralytics/assets/releases/download/v8.4.0/yolo26x.pt",
    # الوجوه: YOLO26 مدرّب على WIDER FACE (akanametov/yolo-face)
    "yolo26m-face.pt": "https://github.com/akanametov/yolo-face/releases/download/1.0.0/yolo26m-face.pt",
    # اللوحات: YOLO11x مدرّب على لوحات السيارات (morsetechlab)
    "license-plate-finetune-v1x.pt":
        "https://huggingface.co/morsetechlab/yolov11-license-plate-detection/resolve/main/license-plate-finetune-v1x.pt",
}
OUTPUT_NAMES = {
    "yolo26x.pt": "yolo26x.onnx",
    "yolo26m-face.pt": "yolo26m-face.onnx",
    "license-plate-finetune-v1x.pt": "yolo11x-plate.onnx",
}

for pt_name, url in SOURCES.items():
    if not Path(pt_name).exists():
        print("downloading", pt_name)
        urllib.request.urlretrieve(url, pt_name)
    model = YOLO(pt_name)
    # nms=True يضع خطوة NMS داخل النموذج نفسه، فيخرج دائماً جدول [1, 300, 6]
    # (YOLO26 لا يحتاج NMS أصلاً لأنه end-to-end)
    onnx_path = model.export(format="onnx", imgsz=640, simplify=True, nms=True)
    shutil.copy(onnx_path, MODELS / OUTPUT_NAMES[pt_name])
    print("saved", MODELS / OUTPUT_NAMES[pt_name])
