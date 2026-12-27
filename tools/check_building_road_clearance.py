import json
import math
from collections import defaultdict
from pathlib import Path
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
MAP_PATH = ROOT / "output" / "mixed-city" / "map.json"
CELL = 60.0


def point(value):
    return float(value["x"]), float(value["y"])


def bezier(curve, t):
    u = 1.0 - t
    a, b, c, d = (point(curve[key]) for key in ("a", "b", "c", "d"))
    return (
        a[0] * u**3 + b[0] * 3 * u * u * t + c[0] * 3 * u * t * t + d[0] * t**3,
        a[1] * u**3 + b[1] * 3 * u * u * t + c[1] * 3 * u * t * t + d[1] * t**3,
    )


def cell(value):
    return math.floor(value / CELL)


def cells_for(bounds):
    min_x, min_y, max_x, max_y = bounds
    for x in range(cell(min_x), cell(max_x) + 1):
        for y in range(cell(min_y), cell(max_y) + 1):
            yield x, y


def point_segment_distance(p, a, b):
    dx, dy = b[0] - a[0], b[1] - a[1]
    length_squared = dx * dx + dy * dy
    if length_squared < 1e-12:
        return math.hypot(p[0] - a[0], p[1] - a[1])
    t = max(0.0, min(1.0, ((p[0] - a[0]) * dx + (p[1] - a[1]) * dy) / length_squared))
    return math.hypot(p[0] - a[0] - t * dx, p[1] - a[1] - t * dy)


def orientation(a, b, c):
    return (b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0])


def segments_intersect(a, b, c, d):
    ab_c, ab_d = orientation(a, b, c), orientation(a, b, d)
    cd_a, cd_b = orientation(c, d, a), orientation(c, d, b)
    if (ab_c > 0) != (ab_d > 0) and (cd_a > 0) != (cd_b > 0):
        return True
    return min(point_segment_distance(a, c, d), point_segment_distance(b, c, d),
               point_segment_distance(c, a, b), point_segment_distance(d, a, b)) < 1e-8


def contains(polygon, p):
    inside = False
    j = len(polygon) - 1
    for i in range(len(polygon)):
        a, b = polygon[i], polygon[j]
        if (a[1] > p[1]) != (b[1] > p[1]):
            crossing_x = (b[0] - a[0]) * (p[1] - a[1]) / (b[1] - a[1]) + a[0]
            if p[0] < crossing_x:
                inside = not inside
        j = i
    return inside


def segment_polygon_distance(a, b, polygon):
    if contains(polygon, a) or contains(polygon, b):
        return 0.0
    best = float("inf")
    for i, c in enumerate(polygon):
        d = polygon[(i + 1) % len(polygon)]
        if segments_intersect(a, b, c, d):
            return 0.0
        best = min(best, point_segment_distance(a, c, d), point_segment_distance(b, c, d),
                   point_segment_distance(c, a, b), point_segment_distance(d, a, b))
    return best


data = json.loads(MAP_PATH.read_text(encoding="utf-8"))
index = defaultdict(list)
road_segments = []
for road in data["roads"]:
    if road["level"] != 0:
        continue
    samples = [bezier(road["centerline"], i / 64) for i in range(65)]
    for a, b in zip(samples, samples[1:]):
        segment_id = len(road_segments)
        road_segments.append((a, b, road))
        bounds = min(a[0], b[0]), min(a[1], b[1]), max(a[0], b[0]), max(a[1], b[1])
        for key in cells_for(bounds):
            index[key].append(segment_id)

sidewalk_width = data["settings"]["city"]["sidewalkWidthMeters"]
violations = []
corridor_violations = set()
corridor_details = []
svg_casing_violations = set()
for building in data["buildings"]:
    polygon = [point(p) for p in building["footprint"]["points"]]
    min_x, max_x = min(p[0] for p in polygon), max(p[0] for p in polygon)
    min_y, max_y = min(p[1] for p in polygon), max(p[1] for p in polygon)
    nearby = set()
    for key in cells_for((min_x - 20, min_y - 20, max_x + 20, max_y + 20)):
        nearby.update(index.get(key, ()))
    worst = None
    for segment_id in nearby:
        a, b, road = road_segments[segment_id]
        distance = segment_polygon_distance(a, b, polygon)
        half_width = road["widthMeters"] * 0.5
        intrusion = half_width - distance
        if intrusion > 1e-5 and (worst is None or intrusion > worst[0]):
            worst = intrusion, road["id"], distance, half_width, a, b
        if half_width + 0.2 - distance > 0.05:
            svg_casing_violations.add(building["id"])
        has_sidewalk = not road["isBridge"] and road["class"] not in ("arterial", "ramp")
        corridor_half_width = half_width + (0.2 + sidewalk_width if has_sidewalk else 0)
        if corridor_half_width - distance > 0.05:
            corridor_violations.add(building["id"])
            corridor_details.append((distance - corridor_half_width, building["id"], road["id"], distance, corridor_half_width))
    if worst is not None:
        violations.append((building["id"], *worst))

violations.sort(key=lambda item: item[1], reverse=True)
print(f"Buildings: {len(data['buildings'])}")
print(f"Ground-road carriageway overlaps: {len(violations)} ({len(violations) / len(data['buildings']):.1%})")
print(f"SVG outer-casing overlaps: {len(svg_casing_violations)} ({len(svg_casing_violations) / len(data['buildings']):.1%})")
print(f"Road+sidewalk corridor overlaps: {len(corridor_violations)} ({len(corridor_violations) / len(data['buildings']):.1%})")
for overflow, building_id, road_id, distance, required in sorted(corridor_details, reverse=True)[:12]:
    print(f"  corridor {building_id:4d} / {road_id:5d}: {distance:5.2f} m vs required {required:5.2f} m")
print("Worst carriageway intrusions (building, road, metres, setback):")
buildings = {building["id"]: building for building in data["buildings"]}
for building_id, intrusion, road_id, distance, half_width, a, b in violations[:12]:
    print(f"  {building_id:4d} / {road_id:5d}: {intrusion:5.2f} m; setback={buildings[building_id]['setbackMeters']:.2f} m; road half-width={half_width:.2f} m")

# Compare the actual SVG coordinates and stroke widths with the JSON source.
svg_path = MAP_PATH.with_name("preview.svg")
root = ET.parse(svg_path).getroot()
namespace = {"s": "http://www.w3.org/2000/svg"}
scale = 1400.0 / data["settings"]["widthMeters"]
svg_height = data["settings"]["heightMeters"] * scale


def svg_points(element):
    return [tuple(map(float, pair.split(","))) for pair in element.attrib["points"].split()]


def expected_points(points):
    return [(p[0] * scale, svg_height - p[1] * scale) for p in points]


def max_coordinate_error(actual, expected):
    return max(math.hypot(a[0] - e[0], a[1] - e[1]) for a, e in zip(actual, expected))


polygons = root.findall("s:polygon", namespace)
building_polygons = polygons[-len(data["buildings"]):]
building_error = 0.0
for element, building in zip(building_polygons, data["buildings"]):
    source = [point(p) for p in building["footprint"]["points"]]
    building_error = max(building_error, max_coordinate_error(svg_points(element), expected_points(source)))

polylines = root.findall("s:polyline", namespace)
road_start = sum(body["kind"] == "river" for body in data["waterBodies"]) + len(data["waterfronts"])
road_error = 0.0
width_error = 0.0
roads = data["roads"]
for layer in range(2):
    elements = polylines[road_start + layer * len(roads):road_start + (layer + 1) * len(roads)]
    for element, road in zip(elements, roads):
        source = [bezier(road["centerline"], i / 4) for i in range(5)]
        road_error = max(road_error, max_coordinate_error(svg_points(element), expected_points(source)))
        expected_width = ((road["widthMeters"] + 0.4) if layer == 0 else road["widthMeters"]) * scale
        if layer == 1:
            expected_width = max(0.7, road["widthMeters"] * scale)
        width_error = max(width_error, abs(float(element.attrib["stroke-width"]) - expected_width))
print(f"SVG building coordinate max error: {building_error:.4f} px")
print(f"SVG road coordinate max error: {road_error:.4f} px")
print(f"SVG road stroke-width max error: {width_error:.4f} px")
