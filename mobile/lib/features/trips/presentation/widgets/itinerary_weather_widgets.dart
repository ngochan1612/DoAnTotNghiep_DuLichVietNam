import 'package:material_ui/material_ui.dart';

import '../../../../core/l10n/strings_vi.dart';
import '../../../../core/theme/app_theme.dart';
import '../../data/trips_repository.dart';

String _hm(DateTime t) => '${t.hour.toString().padLeft(2, '0')}:${t.minute.toString().padLeft(2, '0')}';

/// Khung dự báo 3 giờ của cảnh báo, ví dụ "13:00–16:00".
String _slot(DateTime start) => '${_hm(start)}–${_hm(start.add(const Duration(hours: 3)))}';

/// Nội dung một cảnh báo thời tiết (P2), giờ theo giờ Việt Nam.
String weatherAlertText(WeatherAlert a) => switch (a.kind) {
      'rain' => S.alertRain(a.value, _slot(a.time)),
      'heavyRain' => S.alertHeavyRain(a.value, _slot(a.time)),
      'thunderstorm' => S.alertThunderstorm(_slot(a.time)),
      'heat' => S.alertHeat(a.value, _slot(a.time)),
      _ => S.alertThunderstorm(_slot(a.time)),
    };

IconData _icon(WeatherAlert a) => switch (a.kind) {
      'heat' => Icons.wb_sunny_outlined,
      'thunderstorm' => Icons.thunderstorm_outlined,
      _ => Icons.umbrella_outlined,
    };

/// Dải trên cùng: số cảnh báo thời tiết của cả lịch trình.
class WeatherAlertBanner extends StatelessWidget {
  const WeatherAlertBanner({super.key, required this.count});
  final int count;

  @override
  Widget build(BuildContext context) => Container(
        width: double.infinity,
        color: TourVColors.warning.withValues(alpha: 0.1),
        padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 8),
        child: Row(children: [
          const Icon(Icons.warning_amber_rounded, color: TourVColors.warning, size: 20),
          const SizedBox(width: 8),
          Expanded(child: Text(S.weatherAlertsBanner(count), style: const TextStyle(color: TourVColors.warning, fontWeight: FontWeight.w600))),
        ]),
      );
}

/// Dự báo của một ngày trong lịch trình. Ngày ngoài 5 ngày tới (chưa tới) thì ghi chú chưa có dự báo; ngày đã qua thì không hiện gì.
class DayWeatherBar extends StatelessWidget {
  const DayWeatherBar({super.key, required this.weather, required this.today});
  final DayWeather? weather;
  final DateTime today;

  @override
  Widget build(BuildContext context) {
    final w = weather;
    final style = Theme.of(context).textTheme.bodySmall;
    if (w == null) return const SizedBox.shrink();
    if (!w.hasForecast) {
      if (!w.date.isAfter(today)) return const SizedBox.shrink();
      return Padding(
        padding: const EdgeInsets.fromLTRB(16, 8, 16, 0),
        child: Text(S.noForecastForDay, style: style),
      );
    }
    if (w.min == null || w.max == null) return const SizedBox.shrink();
    return Padding(
      padding: const EdgeInsets.fromLTRB(12, 4, 16, 0),
      child: Row(children: [
        if (w.icon != null)
          Image.network('https://openweathermap.org/img/wn/${w.icon}.png',
              width: 32, height: 32, errorBuilder: (_, _, _) => const Icon(Icons.cloud_outlined, size: 20)),
        const SizedBox(width: 4),
        Expanded(child: Text(S.dayForecast(w.min!, w.max!, w.rainChance ?? 0), style: style)),
      ]),
    );
  }
}

/// Thời tiết dưới tên một điểm trong 5 ngày tới: một dòng gọn (biểu tượng + nhiệt độ + mô tả, vd "29°C · Ít mây"), rồi các
/// cảnh báo nổi bật (mưa lớn, dông, nắng nóng) kèm gợi ý giờ khô ráo hơn. Ngoài 5 ngày tới thì không có gì.
class ItemWeatherLines extends StatelessWidget {
  const ItemWeatherLines({super.key, required this.weather});
  final ItemWeather? weather;

  @override
  Widget build(BuildContext context) {
    final w = weather;
    if (w == null || (w.temperature == null && w.alerts.isEmpty)) return const SizedBox.shrink();
    final small = Theme.of(context).textTheme.bodySmall;
    final detail = S.itemWeatherDetail(w.humidity, w.rainMm);
    return Padding(
      padding: const EdgeInsets.only(top: 4),
      child: Column(crossAxisAlignment: CrossAxisAlignment.start, mainAxisSize: MainAxisSize.min, children: [
        if (w.temperature != null)
          Tooltip(
            message: detail,
            child: Row(key: const Key('item_weather_line'), mainAxisSize: MainAxisSize.min, children: [
              if (w.weatherIcon != null)
                Image.network('https://openweathermap.org/img/wn/${w.weatherIcon}.png',
                    width: 20, height: 20, errorBuilder: (_, _, _) => const Icon(Icons.cloud_outlined, size: 16))
              else
                const Icon(Icons.cloud_outlined, size: 16),
              const SizedBox(width: 4),
              Flexible(
                child: Text(S.itemWeather(w.temperature!, w.description),
                    maxLines: 1,
                    overflow: TextOverflow.ellipsis,
                    style: small,
                    semanticsLabel: detail.isEmpty ? null : '${S.itemWeather(w.temperature!, w.description)} · $detail'),
              ),
            ]),
          ),
        for (final a in w.alerts)
          Row(children: [
            Icon(_icon(a), size: 16, color: a.danger ? TourVColors.danger : TourVColors.warning),
            const SizedBox(width: 4),
            Expanded(
              child: Text(weatherAlertText(a),
                  style: small?.copyWith(color: a.danger ? TourVColors.danger : TourVColors.warning, fontWeight: FontWeight.w600)),
            ),
          ]),
        if (w.drierTime != null)
          Padding(
            padding: const EdgeInsets.only(top: 2),
            child: Text(S.drierTime(w.drierTime!), style: small?.copyWith(color: TourVColors.primary)),
          ),
      ]),
    );
  }
}
