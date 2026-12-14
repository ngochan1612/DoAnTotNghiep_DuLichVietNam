import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../../core/l10n/strings_vi.dart';
import '../providers/places_providers.dart';

/// Chọn một tỉnh/thành hoặc "Toàn quốc" (null). Dùng cho bản đồ điểm giá cao và bảng xếp hạng đóng góp.
class ProvinceFilter extends ConsumerWidget {
  const ProvinceFilter({super.key, required this.value, required this.onChanged});
  final int? value;
  final ValueChanged<int?> onChanged;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final provinces = ref.watch(provincesProvider).value ?? const [];
    final known = value == null || provinces.any((p) => p.id == value);
    return DropdownButtonFormField<int?>(
      key: const Key('province_filter'),
      initialValue: known ? value : null,
      isExpanded: true,
      decoration: const InputDecoration(labelText: S.province, isDense: true),
      items: [
        const DropdownMenuItem<int?>(value: null, child: Text(S.nationwide)),
        for (final p in provinces) DropdownMenuItem<int?>(value: p.id, child: Text(p.name)),
      ],
      onChanged: onChanged,
    );
  }
}
