import 'dart:async';

import 'package:flutter_map/flutter_map.dart';
import 'package:flutter_map_marker_cluster/flutter_map_marker_cluster.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:latlong2/latlong.dart';
import 'package:material_ui/material_ui.dart';

import '../../../../core/api/api_exception.dart';
import '../../../../core/l10n/strings_vi.dart';
import '../../../../core/location/location_service.dart';
import '../../../../core/map/osm_map.dart';
import '../../../../core/theme/app_theme.dart';
import '../../data/places_repository.dart';
import '../../domain/place_models.dart';
import '../providers/places_providers.dart';

/// Khung bao Việt Nam (cả các đảo) để tìm trên toàn quốc khi người dùng gõ từ khóa hoặc chọn tỉnh.
const _vietnamBounds = (minLat: 6.0, minLng: 100.0, maxLat: 24.0, maxLng: 118.0);

/// Khung bao các kết quả, hoặc null khi chúng gần như trùng một điểm (khi đó phóng tới điểm đầu tiên).
LatLngBounds? resultBounds(List<PlaceMarker> places) {
  if (places.isEmpty) return null;
  var minLat = places.first.latitude, maxLat = minLat, minLng = places.first.longitude, maxLng = minLng;
  for (final p in places) {
    if (p.latitude < minLat) minLat = p.latitude;
    if (p.latitude > maxLat) maxLat = p.latitude;
    if (p.longitude < minLng) minLng = p.longitude;
    if (p.longitude > maxLng) maxLng = p.longitude;
  }
  if (maxLat - minLat < 0.005 && maxLng - minLng < 0.005) return null;
  return LatLngBounds(LatLng(minLat, minLng), LatLng(maxLat, maxLng));
}

/// DD02: bản đồ địa điểm có gom cụm (nền OpenStreetMap). Tải ghim theo vùng đang nhìn mỗi khi người dùng dừng kéo/zoom.
/// Khi có từ khóa hoặc tỉnh (DD01), tìm trên toàn quốc rồi đưa bản đồ tới các kết quả.
/// Không tìm gì thì mở ngay tại chỗ người dùng đang đứng nếu đã cho phép vị trí; nút "Vị trí của tôi" hỏi quyền khi bấm.
class PlacesMap extends ConsumerStatefulWidget {
  const PlacesMap({super.key, this.q = '', this.provinceId, this.categoryId, this.center});

  final String q;
  final int? provinceId;
  final int? categoryId;

  /// Vị trí người dùng (khi bật "Gần tôi"), nếu không thì nhìn toàn Việt Nam.
  final ({double lat, double lng})? center;

  @override
  ConsumerState<PlacesMap> createState() => _PlacesMapState();
}

class _PlacesMapState extends ConsumerState<PlacesMap> {
  static const _limit = 500;

  final _controller = MapController();
  bool _ready = false;
  Timer? _debounce;
  List<PlaceMarker> _places = const [];
  List<Marker> _markers = const [];
  PlaceMarker? _selected;
  bool _loading = false;
  bool _truncated = false;
  bool _noResults = false;
  int _request = 0;

  /// Chấm xanh vị trí của tôi: chỉ hiện khi đã có quyền vị trí.
  LatLng? _me;
  bool _locating = false;

  bool get _searching => widget.q.trim().isNotEmpty || widget.provinceId != null;

  @override
  void didUpdateWidget(PlacesMap old) {
    super.didUpdateWidget(old);
    final c = widget.center;
    if (c != null && c != old.center && _ready) {
      _controller.move(LatLng(c.lat, c.lng), 14);
    }
    if (old.q.trim() != widget.q.trim() || old.provinceId != widget.provinceId) {
      _searchAll();
    } else if (old.categoryId != widget.categoryId) {
      _scheduleLoad();
    }
  }

  @override
  void dispose() {
    _debounce?.cancel();
    _controller.dispose();
    super.dispose();
  }

  LocationService get _location => ref.read(locationServiceProvider);

  void _onReady() {
    _ready = true;
    // Mở bản đồ khi đã gõ từ khóa/chọn tỉnh ở dạng danh sách: đi thẳng tới kết quả (trừ khi đang "Gần tôi").
    if (_searching && widget.center == null) {
      _searchAll();
    } else {
      _scheduleLoad();
      if (widget.center == null) _startAtMyLocation();
    }
  }

  /// Mở bản đồ tại chỗ người dùng đang đứng, nếu họ đã cho phép vị trí từ trước (không hỏi quyền ở đây).
  Future<void> _startAtMyLocation() async {
    final pos = await _location.currentIfAllowed();
    if (pos == null || !mounted) return;
    setState(() => _me = LatLng(pos.lat, pos.lng));
    // Trong lúc chờ GPS người dùng đã gõ tìm hoặc bật "Gần tôi": để bản đồ theo kết quả đó.
    if (_searching || widget.center != null) return;
    _controller.move(_me!, 14);
  }

  /// Nút "Vị trí của tôi": hỏi quyền nếu cần rồi đưa bản đồ về chỗ người dùng đang đứng.
  Future<void> _goToMyLocation() async {
    if (_locating) return;
    setState(() => _locating = true);
    try {
      final pos = await _location.current();
      if (!mounted) return;
      setState(() => _me = LatLng(pos.lat, pos.lng));
      _controller.move(_me!, 15);
    } on LocationException catch (e) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(SnackBar(
        content: Text(e.message),
        action: e.canOpenSettings ? SnackBarAction(label: S.openSettings, onPressed: _location.openSettings) : null,
      ));
    } finally {
      if (mounted) setState(() => _locating = false);
    }
  }

  void _scheduleLoad() {
    _debounce?.cancel();
    _debounce = Timer(const Duration(milliseconds: 350), _load);
  }

  Future<List<PlaceMarker>> _fetch(({double minLat, double minLng, double maxLat, double maxLng}) b) =>
      ref.read(placesRepositoryProvider).map(
            minLat: b.minLat,
            minLng: b.minLng,
            maxLat: b.maxLat,
            maxLng: b.maxLng,
            q: widget.q,
            provinceId: widget.provinceId,
            categoryId: widget.categoryId,
            limit: _limit,
          );

  /// Vùng đang nhìn (kéo, phóng to).
  Future<void> _load() async {
    if (!_ready || !mounted) return;
    final request = ++_request;
    setState(() => _loading = true);
    try {
      final b = _controller.camera.visibleBounds;
      // Nhớ vùng đang xem để "Gợi ý → Vùng bản đồ" gợi ý đúng chỗ này.
      ref.read(mapAreaProvider.notifier).set(MapArea.fromBounds(south: b.south, west: b.west, north: b.north, east: b.east));
      final places = await _fetch((minLat: b.south, minLng: b.west, maxLat: b.north, maxLng: b.east));
      if (!mounted || request != _request) return;
      _show(places);
    } on ApiException catch (e) {
      _fail(request, e);
    }
  }

  /// Từ khóa hoặc tỉnh vừa đổi: tìm trên toàn quốc rồi đưa bản đồ tới các kết quả.
  Future<void> _searchAll() async {
    if (!_ready || !mounted) return;
    if (!_searching) {
      setState(() => _noResults = false);
      _scheduleLoad();
      return;
    }
    _debounce?.cancel();
    final request = ++_request;
    setState(() => _loading = true);
    try {
      final places = await _fetch(_vietnamBounds);
      if (!mounted || request != _request) return;
      _show(places);
      setState(() {
        _noResults = places.isEmpty;
        // Một kết quả duy nhất: mở sẵn thẻ thông tin của nó.
        _selected = places.length == 1 ? places.first : null;
      });
      if (places.isEmpty) return;
      final bounds = resultBounds(places);
      if (bounds == null) {
        _controller.move(LatLng(places.first.latitude, places.first.longitude), 16);
      } else {
        _controller.fitCamera(CameraFit.bounds(bounds: bounds, padding: const EdgeInsets.all(64)));
      }
    } on ApiException catch (e) {
      _fail(request, e);
    }
  }

  void _show(List<PlaceMarker> places) {
    final shown = {for (final p in _places) p.id};
    final same = places.length == shown.length && places.every((p) => shown.contains(p.id));
    setState(() {
      // Giữ nguyên danh sách ghim khi kết quả không đổi (để cụm không bị dựng lại, thẻ thông tin không bị đóng).
      if (!same) {
        _places = places;
        _markers = [
          for (final p in places)
            pinMarker(key: ValueKey(p.id), point: LatLng(p.latitude, p.longitude), color: TourVColors.primary),
        ];
        if (_selected != null && !places.any((p) => p.id == _selected!.id)) _selected = null;
      }
      _truncated = places.length >= _limit;
      _loading = false;
    });
  }

  void _fail(int request, ApiException e) {
    if (!mounted || request != _request) return;
    setState(() => _loading = false);
    ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.message)));
  }

  void _select(Marker m) {
    final id = (m.key as ValueKey<String>?)?.value;
    final p = _places.where((p) => p.id == id).firstOrNull;
    if (p != null) setState(() => _selected = p);
  }

  @override
  Widget build(BuildContext context) {
    final c = widget.center;
    final selected = _selected;
    final notice = _noResults && _searching
        ? S.noPlaces
        : _truncated
            ? S.mapTooMany(_markers.length)
            : null;
    return Stack(
      children: [
        FlutterMap(
          mapController: _controller,
          options: MapOptions(
            initialCenter: c == null ? vietnamCenter : LatLng(c.lat, c.lng),
            initialZoom: c == null ? 5.2 : 14,
            minZoom: 4,
            maxZoom: 19,
            interactionOptions: mapInteraction,
            onMapReady: _onReady,
            // Kéo, phóng, bấm cụm hay đi tới kết quả: tải lại ghim khi bản đồ đứng yên 350 ms.
            onPositionChanged: (_, _) => _scheduleLoad(),
            onTap: (_, _) => setState(() => _selected = null),
          ),
          children: [
            osmTileLayer(),
            if (_me != null) MarkerLayer(markers: [myLocationMarker(_me!)]),
            MarkerClusterLayerWidget(
              options: MarkerClusterLayerOptions(
                markers: _markers,
                maxClusterRadius: 60,
                size: const Size(44, 44),
                padding: const EdgeInsets.all(64),
                centerMarkerOnClick: false,
                showPolygon: false,
                onMarkerTap: _select,
                builder: (context, markers) => clusterBubble(markers.length),
              ),
            ),
            osmAttribution(),
          ],
        ),
        if (_loading) const Positioned(top: 0, left: 0, right: 0, child: LinearProgressIndicator(minHeight: 2)),
        Positioned(
          top: 12,
          right: 12,
          child: FloatingActionButton.small(
            key: const Key('my_location'),
            heroTag: 'map_my_location',
            tooltip: S.myLocation,
            backgroundColor: Colors.white,
            foregroundColor: TourVColors.primary,
            onPressed: _goToMyLocation,
            child: _locating
                ? const SizedBox(width: 18, height: 18, child: CircularProgressIndicator(strokeWidth: 2))
                : Icon(_me != null ? Icons.my_location : Icons.location_searching),
          ),
        ),
        if (notice != null || selected != null)
          Positioned(
            left: 12,
            right: 12,
            bottom: 28,
            child: Column(mainAxisSize: MainAxisSize.min, children: [
              if (selected != null)
                MapInfoCard(
                  title: selected.name,
                  subtitle: '★ ${selected.rating.toStringAsFixed(1)}',
                  onOpen: () => context.push('/places/${selected.id}'),
                  onClose: () => setState(() => _selected = null),
                ),
              if (notice != null)
                Card(
                  child: Padding(
                    padding: const EdgeInsets.all(10),
                    child: Text(notice, key: const Key('map_notice'), textAlign: TextAlign.center),
                  ),
                ),
            ]),
          ),
      ],
    );
  }
}
