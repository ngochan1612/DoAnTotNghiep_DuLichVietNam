import 'package:flutter_map/flutter_map.dart';
import 'package:latlong2/latlong.dart';
import 'package:material_ui/material_ui.dart';
import 'package:url_launcher/url_launcher.dart';

import '../l10n/strings_vi.dart';
import '../theme/app_theme.dart';

/// Bản đồ nền OpenStreetMap (chốt 05/12/2026, thay Google Maps): không cần API key hay thẻ thanh toán.
/// Ảnh bản đồ lấy từ máy chủ tile.openstreetmap.org, chỉ dành cho lượng dùng nhỏ (chạy thử, demo) — phải ghi nguồn
/// trên bản đồ và gửi User-Agent riêng của app. flutter_map tự lưu đệm ảnh đã tải.

/// Giữa Việt Nam, để nhìn toàn quốc.
const vietnamCenter = LatLng(16.0, 106.0);

/// Không xoay bản đồ: phía trên luôn là hướng Bắc.
const mapInteraction = InteractionOptions(flags: InteractiveFlag.all & ~InteractiveFlag.rotate);

TileLayer osmTileLayer() => TileLayer(
      urlTemplate: 'https://tile.openstreetmap.org/{z}/{x}/{y}.png',
      userAgentPackageName: 'com.example.tourv_mobile',
      maxNativeZoom: 19,
    );

/// Ghi nguồn bắt buộc của OpenStreetMap, luôn hiện ở góc bản đồ; bấm vào mở trang bản quyền.
/// Chữ nhỏ, chỉ một dấu ©, để vừa cả bản đồ hẹp (thẻ bản đồ trên điện thoại 360 dp).
Widget osmAttribution() => SafeArea(
      child: Align(
        alignment: Alignment.bottomRight,
        child: Material(
          color: Colors.white.withValues(alpha: 0.85),
          child: InkWell(
            onTap: () => launchUrl(Uri.parse('https://www.openstreetmap.org/copyright'), mode: LaunchMode.externalApplication),
            child: const Padding(
              padding: EdgeInsets.symmetric(horizontal: 4, vertical: 2),
              child: Text(S.osmCredit, style: TextStyle(fontSize: 11, color: Colors.black87)),
            ),
          ),
        ),
      ),
    );

/// Ghim địa điểm: mũi ghim chạm đúng tọa độ.
Marker pinMarker({required LatLng point, Key? key, Color color = TourVColors.danger, VoidCallback? onTap}) => Marker(
      key: key,
      point: point,
      width: 40,
      height: 40,
      alignment: Alignment.topCenter,
      child: GestureDetector(
        onTap: onTap,
        child: Icon(Icons.location_on, size: 40, color: color, shadows: const [Shadow(blurRadius: 3, color: Colors.black38)]),
      ),
    );

/// Chấm xanh "vị trí của tôi".
Marker myLocationMarker(LatLng point) => Marker(
      key: const Key('map_me'),
      point: point,
      width: 22,
      height: 22,
      child: Container(
        decoration: BoxDecoration(
          color: Colors.blue,
          shape: BoxShape.circle,
          border: Border.all(color: Colors.white, width: 3),
          boxShadow: const [BoxShadow(blurRadius: 4, color: Colors.black26)],
        ),
      ),
    );

/// Thay cho cửa sổ thông tin của ghim: thẻ ở cuối bản đồ, bấm để mở chi tiết.
class MapInfoCard extends StatelessWidget {
  const MapInfoCard({super.key, required this.title, this.subtitle, required this.onOpen, required this.onClose});
  final String title;
  final String? subtitle;
  final VoidCallback onOpen;
  final VoidCallback onClose;

  @override
  Widget build(BuildContext context) => Card(
        key: const Key('map_info'),
        child: ListTile(
          title: Text(title, maxLines: 2, overflow: TextOverflow.ellipsis),
          subtitle: subtitle == null ? null : Text(subtitle!),
          onTap: onOpen,
          trailing: Row(mainAxisSize: MainAxisSize.min, children: [
            const Icon(Icons.chevron_right),
            IconButton(tooltip: S.close, icon: const Icon(Icons.close), onPressed: onClose),
          ]),
        ),
      );
}

/// Ô tròn đếm số địa điểm trong một cụm.
Widget clusterBubble(int count) => Container(
      decoration: BoxDecoration(
        color: TourVColors.primary.withValues(alpha: 0.9),
        shape: BoxShape.circle,
        border: Border.all(color: Colors.white, width: 2),
        boxShadow: const [BoxShadow(blurRadius: 4, color: Colors.black26)],
      ),
      alignment: Alignment.center,
      child: Text(count > 999 ? '999+' : '$count',
          style: const TextStyle(color: Colors.white, fontWeight: FontWeight.w700, fontSize: 13)),
    );

/// Một ghim trên [PinsMap]: bấm ghim hiện thẻ thông tin, bấm thẻ thì [onOpen].
class MapPin {
  const MapPin({required this.id, required this.point, required this.title, this.subtitle, required this.onOpen});
  final String id;
  final LatLng point;
  final String title;
  final String? subtitle;
  final VoidCallback onOpen;
}

/// Bản đồ ít ghim (dấu chân, bản đồ mùa): mở vừa khung tất cả các ghim; không có ghim thì nhìn toàn Việt Nam.
class PinsMap extends StatefulWidget {
  const PinsMap({super.key, required this.pins, this.color = TourVColors.primary});
  final List<MapPin> pins;
  final Color color;

  @override
  State<PinsMap> createState() => _PinsMapState();
}

class _PinsMapState extends State<PinsMap> {
  String? _selected;

  @override
  Widget build(BuildContext context) {
    final pins = widget.pins;
    final selected = pins.where((p) => p.id == _selected).firstOrNull;
    return Stack(children: [
      FlutterMap(
        options: MapOptions(
          initialCenter: pins.length == 1 ? pins.first.point : vietnamCenter,
          initialZoom: pins.length == 1 ? 13 : 5.2,
          initialCameraFit: pins.length < 2
              ? null
              : CameraFit.coordinates(
                  coordinates: [for (final p in pins) p.point], padding: const EdgeInsets.all(48), maxZoom: 15),
          minZoom: 4,
          maxZoom: 19,
          interactionOptions: mapInteraction,
          onTap: (_, _) => setState(() => _selected = null),
        ),
        children: [
          osmTileLayer(),
          MarkerLayer(markers: [
            for (final p in pins)
              pinMarker(
                key: Key('pin_${p.id}'),
                point: p.point,
                color: widget.color,
                onTap: () => setState(() => _selected = p.id),
              ),
          ]),
          osmAttribution(),
        ],
      ),
      if (selected != null)
        Positioned(
          left: 12,
          right: 12,
          bottom: 28,
          child: MapInfoCard(
            title: selected.title,
            subtitle: selected.subtitle,
            onOpen: selected.onOpen,
            onClose: () => setState(() => _selected = null),
          ),
        ),
    ]);
  }
}
