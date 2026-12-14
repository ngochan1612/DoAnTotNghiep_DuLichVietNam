import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:tourv_mobile/core/l10n/strings_vi.dart';
import 'package:tourv_mobile/core/theme/app_theme.dart';
import 'package:tourv_mobile/features/trips/data/trips_repository.dart';
import 'package:tourv_mobile/features/trips/presentation/widgets/itinerary_weather_widgets.dart';

void main() {
  // Same shape as GET /api/v1/itineraries/{id}/weather
  final json = {
    'itineraryId': 'it1',
    'alertCount': 2,
    'days': [
      {
        'dayId': 'd1',
        'date': '2026-12-01',
        'hasForecast': true,
        'summary': {'date': '2026-12-01', 'minTemperature': 18, 'maxTemperature': 26, 'description': 'mưa vừa', 'icon': '10d', 'rainChance': 0.8, 'humidity': 85, 'rainMm': 6.2},
        'items': [
          {
            'itemId': 'hill',
            'time': '2026-12-01T06:00:00Z',
            'temperature': 24,
            'description': 'mưa vừa',
            'weatherIcon': '10d',
            'humidity': 85,
            'rainMm': 3.4,
            'rainChance': 0.8,
            'alerts': [
              {'kind': 'rain', 'level': 'warning', 'time': '2026-12-01T06:00:00Z', 'value': 0.8},
              {'kind': 'thunderstorm', 'level': 'danger', 'time': '2026-12-01T09:00:00Z', 'value': 0},
            ],
            'drierTime': '07:00:00',
          },
          {'itemId': 'museum', 'time': '2026-12-01T06:00:00Z', 'temperature': 29, 'description': 'mây thưa', 'weatherIcon': '02d', 'humidity': 70, 'rainMm': 0, 'rainChance': 0.1, 'alerts': [], 'drierTime': null},
        ],
      },
      {'dayId': 'd2', 'date': '2026-12-08', 'hasForecast': false, 'summary': null, 'items': []},
    ],
    'fetchedAt': '2026-11-29T05:00:00Z',
  };

  group('Itinerary weather (P2)', () {
    test('JSON: alerts in Vietnam time, level, drier time, days by id', () {
      final w = ItineraryWeather.fromJson(json);
      expect(w.alertCount, 2);
      final d1 = w.days['d1']!;
      expect(d1.hasAlerts, isTrue);
      expect(d1.max, 26);
      final hill = d1.items['hill']!;
      expect(hill.alerts.first.time.hour, 13, reason: '06:00 UTC is 13:00 in Vietnam');
      expect(hill.alerts.last.danger, isTrue);
      expect(hill.drierTime, '07:00');
      expect(d1.items['museum']!.alerts, isEmpty);
      expect(w.days['d2']!.hasForecast, isFalse);
      expect((hill.temperature, hill.weatherIcon, hill.humidity, hill.rainMm), (24.0, '10d', 85.0, 3.4));
    });

    test('weather line text and the 5-day window of the forecast', () {
      expect(S.itemWeather(28.6, 'ít mây'), '29°C · Ít mây');
      expect(S.itemWeather(24, ''), '24°C');
      expect(S.itemWeatherDetail(85, 3.4), 'Độ ẩm 85% · Mưa 3,4 mm');
      expect(S.itemWeatherDetail(70, 0), 'Độ ẩm 70%');
      final today = DateTime(2026, 12, 6, 21);
      expect(hasForecastDay(DateTime(2026, 12, 6), today), isTrue);
      expect(hasForecastDay(DateTime(2026, 12, 11), today), isTrue);
      expect(hasForecastDay(DateTime(2026, 12, 12), today), isFalse);
      expect(hasForecastDay(DateTime(2026, 12, 5), today), isFalse);
    });

    test('draft weather (not saved yet): days by date, stops by place id', () {
      final w = ItineraryWeather.fromPreview({
        'alertCount': 0,
        'days': [
          {'dayId': '00000000-0000-0000-0000-000000000000', 'date': '2026-12-08', 'hasForecast': true, 'summary': null,
            'items': [{'itemId': 'place-1', 'time': '2026-12-08T02:00:00Z', 'temperature': 27, 'description': 'mây rải rác', 'weatherIcon': '03d',
              'humidity': 75, 'rainMm': 0, 'rainChance': 0.2, 'alerts': [], 'drierTime': null}]},
        ],
      });
      expect(w.days[weatherDayKey(DateTime(2026, 12, 8))]!.items['place-1']!.description, 'mây rải rác');
    });

    test('alert texts', () {
      final at = DateTime(2026, 12, 1, 13);
      expect(weatherAlertText(WeatherAlert(kind: 'rain', danger: false, time: at, value: 0.75)), 'Khả năng mưa 75% (13:00–16:00)');
      expect(weatherAlertText(WeatherAlert(kind: 'heavyRain', danger: true, time: at, value: 12.3)), 'Mưa to, khoảng 12,3 mm (13:00–16:00)');
      expect(weatherAlertText(WeatherAlert(kind: 'thunderstorm', danger: true, time: DateTime(2026, 12, 1, 22), value: 0)),
          'Có dông (22:00–01:00)');
      expect(weatherAlertText(WeatherAlert(kind: 'heat', danger: false, time: at, value: 36)), 'Nắng nóng 36°C (13:00–16:00)');
    });
  });

  testWidgets('stop shows its warnings and the drier time; days show forecast or a note', (tester) async {
    final w = ItineraryWeather.fromJson(json);
    await tester.pumpWidget(MaterialApp(
      theme: TourVTheme.light,
      home: Scaffold(
        body: Column(children: [
          DayWeatherBar(weather: w.days['d1'], today: DateTime(2026, 11, 29)),
          ItemWeatherLines(weather: w.days['d1']!.items['hill']),
          ItemWeatherLines(weather: w.days['d1']!.items['museum']),
          DayWeatherBar(weather: w.days['d2'], today: DateTime(2026, 11, 29)),
          // a past day: nothing
          DayWeatherBar(weather: w.days['d2'], today: DateTime(2026, 12, 9)),
        ]),
      ),
    ));
    expect(tester.takeException(), isNull);
    expect(find.text('Dự báo: 18°–26° · Mưa 80%'), findsOneWidget);
    expect(find.text('Khả năng mưa 80% (13:00–16:00)'), findsOneWidget);
    // every stop of the next 5 days has its weather line, with or without a warning
    expect(find.text('24°C · Mưa vừa'), findsOneWidget);
    expect(find.text('29°C · Mây thưa'), findsOneWidget);
    expect(find.byKey(const Key('item_weather_line')), findsNWidgets(2));
    expect(find.text('Có dông (16:00–19:00)'), findsOneWidget);
    expect(find.text('Gợi ý: đổi sang khoảng 07:00 để tránh mưa'), findsOneWidget);
    expect(find.text('Chưa có dự báo cho ngày này (chỉ xem được 5 ngày tới).'), findsOneWidget);
  });
}
