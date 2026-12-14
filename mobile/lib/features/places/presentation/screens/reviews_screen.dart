import 'package:material_ui/material_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../../core/l10n/strings_vi.dart';
import '../providers/places_providers.dart';
import '../widgets/review_widgets.dart';

/// DD04: toàn bộ đánh giá của một địa điểm (phân trang cursor).
class ReviewsScreen extends ConsumerWidget {
  const ReviewsScreen({super.key, required this.placeId, this.placeName});
  final String placeId;
  final String? placeName;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final state = ref.watch(reviewsControllerProvider(placeId));
    final controller = ref.read(reviewsControllerProvider(placeId).notifier);
    return Scaffold(
      appBar: AppBar(title: Text(placeName ?? S.reviews)),
      body: NotificationListener<ScrollNotification>(
        onNotification: (n) {
          if (n.metrics.pixels > n.metrics.maxScrollExtent - 300) controller.loadMore();
          return false;
        },
        child: RefreshIndicator(
          onRefresh: controller.reload,
          child: ListView.separated(
            padding: const EdgeInsets.all(16),
            itemCount: state.items.length + 1,
            separatorBuilder: (_, _) => const Divider(height: 1),
            itemBuilder: (context, i) {
              if (i < state.items.length) return ReviewTile(review: state.items[i]);
              if (state.error != null) {
                return Column(children: [
                  Text(state.error!),
                  TextButton(onPressed: controller.loadMore, child: const Text(S.retry)),
                ]);
              }
              if (state.loading) {
                return const Padding(padding: EdgeInsets.all(16), child: Center(child: CircularProgressIndicator()));
              }
              return state.items.isEmpty
                  ? const Padding(padding: EdgeInsets.all(24), child: Text(S.noReviews, textAlign: TextAlign.center))
                  : const SizedBox(height: 24);
            },
          ),
        ),
      ),
    );
  }
}
