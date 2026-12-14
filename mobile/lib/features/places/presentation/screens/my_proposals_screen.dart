import 'package:material_ui/material_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../../core/api/api_exception.dart';
import '../../../../core/l10n/strings_vi.dart';
import '../../../../core/theme/app_theme.dart';
import '../providers/places_providers.dart';
import '../widgets/place_widgets.dart';
import '../widgets/review_widgets.dart';
import '../../../../core/widgets/state_views.dart';

/// DD05: theo dõi trạng thái các đề xuất của tôi (chờ duyệt / đã duyệt / bị từ chối kèm lý do).
class MyProposalsScreen extends ConsumerWidget {
  const MyProposalsScreen({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final proposals = ref.watch(myProposalsProvider);
    return Scaffold(
      appBar: AppBar(title: const Text(S.myProposals)),
      floatingActionButton: FloatingActionButton(
        tooltip: S.proposePlace,
        onPressed: () => context.push('/propose-place'),
        child: const Icon(Icons.add_location_alt_outlined),
      ),
      body: RefreshIndicator(
        onRefresh: () => ref.refresh(myProposalsProvider.future),
        child: proposals.when(
          loading: () => const SkeletonList(),
          error: (e, _) => ListView(children: [
            Padding(
              padding: const EdgeInsets.all(32),
              child: Text(e is ApiException ? e.message : S.unknownError, textAlign: TextAlign.center),
            ),
          ]),
          data: (items) => items.isEmpty
              ? ListView(children: const [Padding(padding: EdgeInsets.all(32), child: Text(S.noProposals, textAlign: TextAlign.center))])
              : ListView.separated(
                  padding: const EdgeInsets.all(16),
                  itemCount: items.length,
                  separatorBuilder: (_, _) => const SizedBox(height: 8),
                  itemBuilder: (context, i) {
                    final p = items[i];
                    return Card(
                      elevation: 0,
                      shape: RoundedRectangleBorder(
                          borderRadius: BorderRadius.circular(16), side: BorderSide(color: Colors.grey.shade200)),
                      child: ListTile(
                        onTap: p.status == 'approved' ? () => context.push('/places/${p.id}') : null,
                        title: Text(p.name, style: const TextStyle(fontWeight: FontWeight.w600)),
                        subtitle: Column(
                          crossAxisAlignment: CrossAxisAlignment.start,
                          children: [
                            Text([p.categoryName, if (p.provinceName != null) p.provinceName!, formatDate(p.createdAt)].join(' · ')),
                            if (p.moderationNote != null)
                              Text(S.rejectReason(p.moderationNote!), style: const TextStyle(color: TourVColors.danger)),
                          ],
                        ),
                        trailing: ProposalStatusChip(status: p.status),
                      ),
                    );
                  },
                ),
        ),
      ),
    );
  }
}
