import 'package:material_ui/material_ui.dart';

import '../../../../core/l10n/strings_vi.dart';
import '../../../../core/utils/format.dart';

/// Chỉ lấy ngày (bỏ giờ phút).
DateTime dateOnly(DateTime d) => DateTime(d.year, d.month, d.day);

/// Cộng ngày theo lịch (không bị lệch vì giờ).
DateTime addDays(DateTime d, int days) => DateTime(d.year, d.month, d.day + days);

/// Số ngày của chuyến đi, tính cả ngày bắt đầu và ngày kết thúc: 10/12 → 12/12 là 3 ngày.
int tripDayCount(DateTime start, DateTime end) =>
    DateTime.utc(end.year, end.month, end.day).difference(DateTime.utc(start.year, start.month, start.day)).inDays + 1;

/// Ngày bắt đầu và ngày dự kiến kết thúc (thay cho ô "Số ngày"). Đổi ngày bắt đầu thì giữ nguyên độ dài chuyến đi;
/// ngày kết thúc chỉ chọn được từ ngày bắt đầu đến hết [maxDays] ngày.
class TripDatesField extends StatelessWidget {
  const TripDatesField({
    super.key,
    required this.start,
    required this.end,
    required this.maxDays,
    required this.firstDate,
    required this.onChanged,
    this.enabled = true,
  });

  final DateTime start;
  final DateTime end;
  final int maxDays;

  /// Ngày sớm nhất được chọn làm ngày bắt đầu.
  final DateTime firstDate;
  final void Function(DateTime start, DateTime end) onChanged;
  final bool enabled;

  Future<void> _pickStart(BuildContext context) async {
    final first = dateOnly(firstDate);
    final picked = await showDatePicker(
      context: context,
      initialDate: start.isBefore(first) ? first : start,
      firstDate: first,
      lastDate: DateTime(2100),
      helpText: S.startDate,
    );
    if (picked == null) return;
    final s = dateOnly(picked);
    onChanged(s, addDays(s, tripDayCount(start, end) - 1));
  }

  Future<void> _pickEnd(BuildContext context) async {
    final picked = await showDatePicker(
      context: context,
      initialDate: end,
      firstDate: start,
      lastDate: addDays(start, maxDays - 1),
      helpText: S.plannedEndDate,
    );
    if (picked != null) onChanged(start, dateOnly(picked));
  }

  Widget _field(BuildContext context, {required Key key, required String label, required DateTime value, required VoidCallback onTap}) =>
      InkWell(
        key: key,
        borderRadius: BorderRadius.circular(12),
        onTap: enabled ? onTap : null,
        child: InputDecorator(
          decoration: InputDecoration(
            labelText: label,
            enabled: enabled,
            suffixIcon: const Icon(Icons.calendar_month),
          ),
          child: Text(formatDay(value)),
        ),
      );

  @override
  Widget build(BuildContext context) {
    final days = tripDayCount(start, end);
    return Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
      Row(children: [
        Expanded(
          child: _field(context, key: const Key('trip_start'), label: S.startDate, value: start, onTap: () => _pickStart(context)),
        ),
        const SizedBox(width: 12),
        Expanded(
          child: _field(context, key: const Key('trip_end'), label: S.plannedEndDate, value: end, onTap: () => _pickEnd(context)),
        ),
      ]),
      Padding(
        padding: const EdgeInsets.only(left: 12, top: 6),
        child: Text(S.tripLength(days, maxDays), style: Theme.of(context).textTheme.bodySmall),
      ),
    ]);
  }
}
