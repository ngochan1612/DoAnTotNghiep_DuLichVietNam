import 'package:flutter_map/flutter_map.dart';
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

/// DD05: người dùng đề xuất địa điểm mới. Tỉnh/thành được xác định từ vị trí; nếu không được thì tự chọn.
/// Đề xuất ở trạng thái chờ duyệt, chỉ hiển thị sau khi quản trị viên duyệt.
class ProposePlaceScreen extends ConsumerStatefulWidget {
  const ProposePlaceScreen({super.key});

  @override
  ConsumerState<ProposePlaceScreen> createState() => _ProposePlaceScreenState();
}

class _ProposePlaceScreenState extends ConsumerState<ProposePlaceScreen> {
  final _form = GlobalKey<FormState>();
  final _name = TextEditingController();
  final _address = TextEditingController();
  final _description = TextEditingController();
  final _hours = TextEditingController();
  final _map = MapController();

  int? _categoryId;
  LatLng? _point;
  Province? _located;
  bool _locateFailed = false;
  int? _chosenProvinceId;
  bool _busy = false;
  bool _locating = false;
  Map<String, List<String>> _serverErrors = const {};

  @override
  void dispose() {
    for (final c in [_name, _address, _description, _hours]) {
      c.dispose();
    }
    _map.dispose();
    super.dispose();
  }

  Future<void> _setPoint(LatLng p) async {
    setState(() {
      _point = p;
      _located = null;
      _locateFailed = false;
    });
    try {
      final province = await ref.read(placesRepositoryProvider).locateProvince(p.latitude, p.longitude);
      if (!mounted || _point != p) return;
      setState(() {
        _located = province;
        _locateFailed = province == null;
      });
    } on ApiException catch (e) {
      if (mounted) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.message)));
    }
  }

  Future<void> _useMyLocation() async {
    setState(() => _locating = true);
    try {
      final pos = await ref.read(locationServiceProvider).current();
      final p = LatLng(pos.lat, pos.lng);
      _map.move(p, 16);
      await _setPoint(p);
    } on LocationException catch (e) {
      if (mounted) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.message)));
    } finally {
      if (mounted) setState(() => _locating = false);
    }
  }

  Future<void> _submit() async {
    setState(() => _serverErrors = const {});
    if (!_form.currentState!.validate()) return;
    if (_point == null) {
      ScaffoldMessenger.of(context).showSnackBar(const SnackBar(content: Text(S.locationRequired)));
      return;
    }
    setState(() => _busy = true);
    try {
      await ref.read(placesRepositoryProvider).propose(
            name: _name.text,
            categoryId: _categoryId!,
            latitude: _point!.latitude,
            longitude: _point!.longitude,
            provinceId: _located == null ? _chosenProvinceId : null,
            address: _address.text,
            description: _description.text,
            openingHoursText: _hours.text,
          );
      if (!mounted) return;
      ref.invalidate(myProposalsProvider);
      ScaffoldMessenger.of(context).showSnackBar(const SnackBar(content: Text(S.proposalSent)));
      context.pushReplacement('/my-proposals');
    } on ApiException catch (e) {
      if (!mounted) return;
      if (e.code == 'province_required') setState(() => _locateFailed = true);
      setState(() => _serverErrors = e.fieldErrors);
      _form.currentState!.validate();
      ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.message), backgroundColor: TourVColors.danger));
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  String? Function(String?) _server(String field, [String? Function(String?)? local]) =>
      (v) => local?.call(v) ?? _serverErrors[field]?.first;

  @override
  Widget build(BuildContext context) {
    final categories = ref.watch(categoriesProvider).value ?? const <Category>[];
    final provinces = ref.watch(provincesProvider).value ?? const <Province>[];
    final theme = Theme.of(context);

    return Scaffold(
      appBar: AppBar(title: const Text(S.proposePlace)),
      body: Form(
        key: _form,
        child: ListView(
          padding: const EdgeInsets.all(16),
          children: [
            TextFormField(
              key: const Key('propose_name'),
              controller: _name,
              maxLength: 200,
              textCapitalization: TextCapitalization.sentences,
              decoration: const InputDecoration(labelText: S.placeName, prefixIcon: Icon(Icons.place_outlined)),
              validator: _server('name', (v) => (v ?? '').trim().isEmpty ? S.placeNameRequired : null),
            ),
            const SizedBox(height: 8),
            DropdownButtonFormField<int>(
              key: const Key('propose_category'),
              initialValue: _categoryId,
              decoration: const InputDecoration(labelText: S.category, prefixIcon: Icon(Icons.category_outlined)),
              items: [for (final c in categories) DropdownMenuItem(value: c.id, child: Text(c.name))],
              onChanged: (v) => setState(() => _categoryId = v),
              validator: (v) => v == null ? S.categoryRequired : null,
            ),
            const SizedBox(height: 16),
            Row(children: [
              Expanded(child: Text(S.location, style: theme.textTheme.titleSmall)),
              TextButton.icon(
                onPressed: _locating ? null : _useMyLocation,
                icon: _locating
                    ? const SizedBox(width: 16, height: 16, child: CircularProgressIndicator(strokeWidth: 2))
                    : const Icon(Icons.my_location),
                label: const Text(S.useMyLocation),
              ),
            ]),
            ClipRRect(
              borderRadius: BorderRadius.circular(16),
              child: SizedBox(
                height: 240,
                // Bản đồ nằm trong trang cuộn: flutter_map tự giữ cử chỉ kéo dọc, trang không cuộn theo.
                child: FlutterMap(
                  mapController: _map,
                  options: MapOptions(
                    initialCenter: vietnamCenter,
                    initialZoom: 5,
                    minZoom: 4,
                    maxZoom: 19,
                    interactionOptions: mapInteraction,
                    onTap: (_, p) => _setPoint(p),
                  ),
                  children: [
                    osmTileLayer(),
                    if (_point != null) MarkerLayer(markers: [pinMarker(key: const Key('picked'), point: _point!)]),
                    osmAttribution(),
                  ],
                ),
              ),
            ),
            const SizedBox(height: 6),
            Text(
              _point == null
                  ? S.pickOnMap
                  : '${S.latLngLabel}: ${_point!.latitude.toStringAsFixed(5)}, ${_point!.longitude.toStringAsFixed(5)}',
              style: theme.textTheme.bodySmall,
            ),
            if (_located != null)
              Padding(
                padding: const EdgeInsets.only(top: 4),
                child: Text(S.locatedIn(_located!.name),
                    style: theme.textTheme.bodyMedium?.copyWith(color: TourVColors.primary, fontWeight: FontWeight.w600)),
              ),
            if (_locateFailed) ...[
              const SizedBox(height: 8),
              Text(S.provinceNotLocated, style: theme.textTheme.bodySmall?.copyWith(color: Colors.orange.shade900)),
              const SizedBox(height: 8),
              DropdownButtonFormField<int>(
                initialValue: _chosenProvinceId,
                decoration: const InputDecoration(labelText: S.province),
                items: [for (final p in provinces) DropdownMenuItem(value: p.id, child: Text(p.name))],
                onChanged: (v) => setState(() => _chosenProvinceId = v),
                validator: (v) => _locateFailed && v == null ? S.chooseProvince : null,
              ),
            ],
            const SizedBox(height: 16),
            TextFormField(
              controller: _address,
              maxLength: 300,
              decoration: const InputDecoration(labelText: S.address, prefixIcon: Icon(Icons.signpost_outlined)),
              validator: _server('address'),
            ),
            TextFormField(
              controller: _description,
              maxLines: 4,
              maxLength: 4000,
              decoration: const InputDecoration(labelText: S.description, alignLabelWithHint: true),
              validator: _server('description'),
            ),
            TextFormField(
              controller: _hours,
              decoration: const InputDecoration(
                labelText: S.openingHoursOptional,
                helperText: S.openingHoursHelper,
                prefixIcon: Icon(Icons.schedule),
              ),
              validator: _server('openingHoursText'),
            ),
            const SizedBox(height: 24),
            FilledButton(
              key: const Key('propose_submit'),
              onPressed: _busy ? null : _submit,
              child: _busy
                  ? const SizedBox(width: 22, height: 22, child: CircularProgressIndicator(strokeWidth: 2.5, color: Colors.white))
                  : const Text(S.submitProposal),
            ),
          ],
        ),
      ),
    );
  }
}
