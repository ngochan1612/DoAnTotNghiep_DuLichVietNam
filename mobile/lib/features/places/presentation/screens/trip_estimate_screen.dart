import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../../core/utils/format.dart';
import '../../data/places_repository.dart';

class TripEstimateScreen extends ConsumerStatefulWidget {
  const TripEstimateScreen({super.key});

  @override
  ConsumerState<TripEstimateScreen> createState() => _TripEstimateScreenState();
}

class _TripEstimateScreenState extends ConsumerState<TripEstimateScreen> {
  final counts = {'people': 1, 'meals': 1, 'tickets': 1, 'rooms': 0, 'nights': 0, 'services': 0};
  final servicePrice = TextEditingController();
  final budget = TextEditingController();
  Map<String, dynamic>? result;
  String? error;
  bool loading = false;

  @override
  void dispose() {
    servicePrice.dispose();
    budget.dispose();
    super.dispose();
  }

  void change(void Function() edit) => setState(() {
    edit();
    result = null;
    error = null;
  });

  Future<void> calculate() async {
    final limit = int.tryParse(budget.text.trim());
    if (budget.text.trim().isNotEmpty && (limit == null || limit < 1 || limit > 1000000000)) {
      setState(() => error = 'Ngân sách phải từ 1 đến 1.000.000.000 đồng.');
      return;
    }
    final raw = servicePrice.text.trim();
    final price = int.tryParse(raw);
    if (counts['services']! > 0 && raw.isNotEmpty && (price == null || price < 1 || price > 1000000000)) {
      setState(() => error = 'Đơn giá phải từ 1 đến 1.000.000.000 đồng.');
      return;
    }
    if ((counts['rooms'] == 0) != (counts['nights'] == 0)) {
      setState(() => error = 'Nhập cả số phòng và số đêm lưu trú.');
      return;
    }
    setState(() { loading = true; error = null; });
    try {
      final data = await ref.read(placesRepositoryProvider).tripEstimate({
        ...counts, if (counts['services']! > 0 && price != null) 'servicePrice': price,
        if (limit != null) 'budget': limit,
      });
      if (mounted) setState(() => result = data);
    } catch (_) {
      if (mounted) setState(() => error = 'Chưa tải được dự toán. Vui lòng thử lại.');
    } finally {
      if (mounted) setState(() => loading = false);
    }
  }

  Widget counter(String key, String label, int max) {
    final value = counts[key]!;
    return Row(children: [
      Expanded(child: Text(label)),
      IconButton(tooltip: 'Giảm $label', icon: const Icon(Icons.remove),
        onPressed: loading || value <= (key == 'people' ? 1 : 0) ? null : () => change(() => counts[key] = value - 1)),
      Text('$value'),
      IconButton(tooltip: 'Tăng $label', icon: const Icon(Icons.add),
        onPressed: loading || value >= max ? null : () => change(() => counts[key] = value + 1)),
    ]);
  }

  @override
  Widget build(BuildContext context) {
    final data = result;
    return Scaffold(appBar: AppBar(title: const Text('Dự toán chuyến đi')), body: ListView(
      padding: const EdgeInsets.all(16), children: [
        counter('people', 'Số người', 20), counter('meals', 'Bữa nhà hàng mỗi người', 1000),
        counter('tickets', 'Vé tham quan mỗi người', 1000), counter('rooms', 'Số phòng', 20),
        counter('nights', 'Số đêm', 365), counter('services', 'Lượt dịch vụ cả nhóm', 1000),
        if (counts['services']! > 0) TextField(controller: servicePrice, enabled: !loading,
          keyboardType: TextInputType.number, onChanged: (_) => change(() {}),
          decoration: const InputDecoration(labelText: 'Đơn giá dịch vụ (đồng/lượt)', hintText: 'Để trống nếu chưa có giá')),
        TextField(controller: budget, enabled: !loading, keyboardType: TextInputType.number,
          onChanged: (_) => change(() {}), decoration: const InputDecoration(labelText: 'Ngân sách cả nhóm (đồng, tùy chọn)')),
        FilledButton(onPressed: loading ? null : calculate, child: Text(loading ? 'Đang tính…' : 'Tính dự toán')),
        if (error != null) Text(error!),
        if (data != null) ...[
          if ((data['lines'] as List).length > data['missingLines'])
            Text('Tạm tính cả nhóm: ${formatVnd(data['knownMin'])} – ${formatVnd(data['knownMax'])}',
            style: Theme.of(context).textTheme.titleMedium),
          if ((data['lines'] as List).length > data['missingLines'] && data['perPersonMin'] != null)
            Text("Bình quân đã biết: ${formatVnd(data['perPersonMin'])} – ${formatVnd(data['perPersonMax'])}/người"),
          if ((data['lines'] as List).isEmpty) const Text('Chưa chọn khoản chi.'),
          if (data['budgetStatus'] != null) Text(switch (data['budgetStatus']) {
            'over' => 'Chi phí đã biết vượt ngân sách.',
            'within' => 'Khoảng dự toán nằm trong ngân sách.',
            'mayExceed' => 'Dự toán có thể vượt ngân sách.',
            _ => 'Chưa đủ dữ liệu để so với ngân sách.',
          }),
          if (data['missingLines'] != 0) Text('Chưa tính ${data['missingLines']} khoản thiếu giá.'),
          for (final line in data['lines']) ListTile(contentPadding: EdgeInsets.zero,
            title: Text("${line['label']} · ${line['quantity']} ${line['unit']}"),
            subtitle: Text(line['min'] == null ? 'Chưa có giá' :
              "${formatVnd(line['min'])} – ${formatVnd(line['max'])}/${line['unit']}\n${line['source'] ?? 'Giá tham khảo'} ${line['verifiedAt'] ?? ''}")),
        ],
      ],
    ));
  }
}
