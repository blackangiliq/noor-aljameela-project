"""
تجهيز صور الاختبار (testdata) لمشروع نور الجميلة.
Prepares the evaluation images + ground-truth labels (YOLO format).

يأخذ عينة ثابتة (seed=42) من:
  1) WIDER FACE  (validation)  -> testdata/faces
  2) Vehicle Registration Plates (Roboflow / Open Images, test split) -> testdata/plates

صيغة ملف الإجابة الصحيحة (label) لكل صورة: سطر لكل جسم
    class  x_center  y_center  width  height     (كلها نسب من 0 إلى 1)

الاستخدام (لا يحتاجه الطالب، الصور جاهزة داخل المستودع):
    python scripts/prepare_testdata.py WIDER_val.zip wider_face_split.zip plates_test.zip
"""
import io
import json
import random
import sys
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
OUT = ROOT / "testdata"

# فئات WIDER التي تمثل "أماكن عامة" (شوارع، تجمعات، مناسبات)
PUBLIC_EVENTS = [
    "0--Parade", "1--Handshaking", "2--Demonstration", "9--Press_Conference",
    "10--People_Marching", "14--Traffic", "21--Festival", "22--Picnic",
    "23--Shoppers", "28--Sports_Fan", "29--Students_Schoolkids", "33--Running",
    "49--Greeting", "52--Photographers", "56--Voter", "59--people--driving--car",
]
PER_EVENT = 3          # 3 صور من كل فئة  => 48 صورة
MIN_FACE = 24          # نتجاهل الصور التي فيها وجه أصغر من 24 بكسل
MAX_FACES = 15
N_PLATES = 45
MIN_PLATE = 20


def write_label(path: Path, boxes, img_w, img_h):
    lines = []
    for x, y, w, h in boxes:
        cx, cy = (x + w / 2) / img_w, (y + h / 2) / img_h
        lines.append(f"0 {cx:.6f} {cy:.6f} {w / img_w:.6f} {h / img_h:.6f}")
    path.write_text("\n".join(lines) + "\n", encoding="utf-8")


def jpeg_size(data: bytes):
    """يقرأ عرض وارتفاع صورة JPEG بدون مكتبات خارجية."""
    f = io.BytesIO(data)
    f.read(2)
    while True:
        marker = f.read(2)
        if len(marker) < 2:
            raise ValueError("bad jpeg")
        length = int.from_bytes(f.read(2), "big")
        if marker[1] in (0xC0, 0xC1, 0xC2):
            f.read(1)
            h = int.from_bytes(f.read(2), "big")
            w = int.from_bytes(f.read(2), "big")
            return w, h
        f.read(length - 2)


def prepare_faces(val_zip, split_zip):
    gt_text = zipfile.ZipFile(split_zip).read(
        "wider_face_split/wider_face_val_bbx_gt.txt").decode().splitlines()
    images, i = {}, 0
    while i < len(gt_text):
        name = gt_text[i].strip(); n = int(gt_text[i + 1]); i += 2
        rows = [list(map(int, gt_text[i + k].split())) for k in range(max(n, 1))]
        i += max(n, 1)
        if n > 0:
            images[name] = rows

    rnd = random.Random(42)
    chosen = []
    for event in PUBLIC_EVENTS:
        cands = []
        for name, rows in sorted(images.items()):
            if not name.startswith(event + "/"):
                continue
            if len(rows) > MAX_FACES:
                continue
            # x y w h blur expression illumination invalid occlusion pose
            if any(r[7] == 1 or r[2] < MIN_FACE or r[3] < MIN_FACE for r in rows):
                continue
            cands.append(name)
        rnd.shuffle(cands)
        chosen += cands[:PER_EVENT]

    zf = zipfile.ZipFile(val_zip)
    (OUT / "faces/images").mkdir(parents=True, exist_ok=True)
    (OUT / "faces/labels").mkdir(parents=True, exist_ok=True)
    for name in chosen:
        data = zf.read("WIDER_val/images/" + name)
        w, h = jpeg_size(data)
        stem = Path(name).stem
        (OUT / "faces/images" / f"{stem}.jpg").write_bytes(data)
        write_label(OUT / "faces/labels" / f"{stem}.txt",
                    [r[:4] for r in images[name]], w, h)
    print("faces:", len(chosen), "images,", sum(len(images[n]) for n in chosen), "faces")


def prepare_plates(plates_zip):
    zf = zipfile.ZipFile(plates_zip)
    coco = json.loads(zf.read("_annotations.coco.json"))
    anns = {}
    for a in coco["annotations"]:
        anns.setdefault(a["image_id"], []).append(a["bbox"])
    imgs = [im for im in coco["images"] if im["id"] in anns
            and len(anns[im["id"]]) <= 5
            and all(b[2] >= MIN_PLATE and b[3] >= MIN_PLATE * 0.4 for b in anns[im["id"]])]
    imgs.sort(key=lambda im: im["file_name"])
    random.Random(42).shuffle(imgs)
    imgs = imgs[:N_PLATES]

    (OUT / "plates/images").mkdir(parents=True, exist_ok=True)
    (OUT / "plates/labels").mkdir(parents=True, exist_ok=True)
    total = 0
    for k, im in enumerate(imgs, 1):
        stem = f"plate_{k:03d}"
        (OUT / "plates/images" / f"{stem}.jpg").write_bytes(zf.read(im["file_name"]))
        write_label(OUT / "plates/labels" / f"{stem}.txt", anns[im["id"]], im["width"], im["height"])
        total += len(anns[im["id"]])
    print("plates:", len(imgs), "images,", total, "plates")


if __name__ == "__main__":
    prepare_faces(sys.argv[1], sys.argv[2])
    prepare_plates(sys.argv[3])
