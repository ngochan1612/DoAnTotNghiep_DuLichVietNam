import 'package:flutter_test/flutter_test.dart';
import 'package:latlong2/latlong.dart';
import 'package:material_ui/material_ui.dart';
import 'package:tourv_mobile/core/l10n/strings_vi.dart';
import 'package:tourv_mobile/core/map/osm_map.dart';

/// Bản đồ nền OpenStreetMap (chốt 05/12/2026): ghim, thẻ thông tin thay cửa sổ thông tin, ghi nguồn OSM.
void main() {
  testWidgets('tapping a pin shows its card, the card opens the place, the map credits OpenStreetMap', (tester) async {
    final opened = <String>[];
    await tester.pumpWidget(MaterialApp(
      home: Scaffold(
        body: PinsMap(pins: [
          MapPin(id: 'a', point: const LatLng(10.7725, 106.698), title: 'Chợ Bến Thành', subtitle: '2 lần', onOpen: () => opened.add('a')),
          MapPin(id: 'b', point: const LatLng(10.7798, 106.6990), title: 'Nhà thờ Đức Bà', onOpen: () => opened.add('b')),
        ]),
      ),
    ));
    await tester.pump();

    expect(find.text(S.osmCredit), findsOneWidget);
    expect(find.byKey(const Key('map_info')), findsNothing);

    await tester.tap(find.byKey(const Key('pin_a')));
    await tester.pump();
    expect(find.text('Chợ Bến Thành'), findsOneWidget);
    expect(find.text('2 lần'), findsOneWidget);

    await tester.tap(find.text('Chợ Bến Thành'));
    expect(opened, ['a']);

    await tester.tap(find.byTooltip(S.close));
    await tester.pump();
    expect(find.byKey(const Key('map_info')), findsNothing);
  });
}
