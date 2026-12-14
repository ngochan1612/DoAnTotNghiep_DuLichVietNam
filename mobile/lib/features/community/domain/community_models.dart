/// Huy hiệu + bảng xếp hạng đóng góp, chi tiêu nhóm, tóm tắt chuyến đi (chốt 06/12/2026).
library;

import '../../social/domain/social_models.dart' show UserSummary;

int _i(Object? v) => (v as num?)?.toInt() ?? 0;
double _d(Object? v) => (v as num?)?.toDouble() ?? 0;
List<Map<String, dynamic>> _maps(Object? v) => [for (final e in (v as List? ?? const [])) Map<String, dynamic>.from(e as Map)];
UserSummary _user(Object? v) => UserSummary.fromJson(Map<String, dynamic>.from(v as Map));
DateTime _date(Object? v) => DateTime.parse(v as String);

// ---------------------------------------------------------------- huy hiệu, bảng xếp hạng

class ContributionCounts {
  const ContributionCounts({
    required this.checkIns,
    required this.provinces,
    required this.approvedPrices,
    required this.reviews,
    required this.approvedProposals,
    required this.publicPosts,
  });
  final int checkIns;
  final int provinces;
  final int approvedPrices;
  final int reviews;
  final int approvedProposals;
  final int publicPosts;

  factory ContributionCounts.fromJson(Map<String, dynamic> j) => ContributionCounts(
        checkIns: _i(j['checkIns']),
        provinces: _i(j['provinces']),
        approvedPrices: _i(j['approvedPrices']),
        reviews: _i(j['reviews']),
        approvedProposals: _i(j['approvedProposals']),
        publicPosts: _i(j['publicPosts']),
      );
}

/// kind: explorer | checkIn | priceHunter | reviewer | mapper | storyteller. Level 0 = chưa đạt.
class UserBadge {
  const UserBadge({required this.kind, required this.level, required this.maxLevel, required this.value, this.nextTarget});
  final String kind;
  final int level;
  final int maxLevel;
  final int value;
  final int? nextTarget;

  bool get earned => level > 0;

  factory UserBadge.fromJson(Map<String, dynamic> j) => UserBadge(
        kind: '${j['kind']}',
        level: _i(j['level']),
        maxLevel: _i(j['maxLevel']),
        value: _i(j['value']),
        nextTarget: (j['nextTarget'] as num?)?.toInt(),
      );
}

class UserBadges {
  const UserBadges({required this.userId, required this.score, required this.counts, required this.badges});
  final String userId;
  final int score;
  final ContributionCounts counts;
  final List<UserBadge> badges;

  factory UserBadges.fromJson(Map<String, dynamic> j) => UserBadges(
        userId: j['userId'] as String,
        score: _i(j['score']),
        counts: ContributionCounts.fromJson(Map<String, dynamic>.from(j['counts'] as Map)),
        badges: _maps(j['badges']).map(UserBadge.fromJson).toList(),
      );
}

class LeaderboardEntry {
  const LeaderboardEntry({required this.rank, required this.user, required this.score, required this.counts, required this.isMe});
  final int rank;
  final UserSummary user;
  final int score;
  final ContributionCounts counts;
  final bool isMe;

  factory LeaderboardEntry.fromJson(Map<String, dynamic> j) => LeaderboardEntry(
        rank: _i(j['rank']),
        user: _user(j['user']),
        score: _i(j['score']),
        counts: ContributionCounts.fromJson(Map<String, dynamic>.from(j['counts'] as Map)),
        isMe: j['isMe'] == true,
      );
}

class Leaderboard {
  const Leaderboard({required this.entries, this.me, required this.days});
  final List<LeaderboardEntry> entries;
  /// Hạng của người xem khi họ không nằm trong top.
  final LeaderboardEntry? me;
  final int days;

  factory Leaderboard.fromJson(Map<String, dynamic> j) => Leaderboard(
        entries: _maps(j['entries']).map(LeaderboardEntry.fromJson).toList(),
        me: j['me'] is Map ? LeaderboardEntry.fromJson(Map<String, dynamic>.from(j['me'] as Map)) : null,
        days: _i(j['days']),
      );
}

// ---------------------------------------------------------------- chi tiêu nhóm

class ExpenseShare {
  const ExpenseShare({required this.user, required this.amount});
  final UserSummary user;
  final int amount;
  factory ExpenseShare.fromJson(Map<String, dynamic> j) => ExpenseShare(user: _user(j['user']), amount: _i(j['amount']));
}

class GroupExpense {
  const GroupExpense({
    required this.id,
    required this.title,
    required this.amount,
    required this.paidBy,
    required this.spentOn,
    this.note,
    required this.isSettlement,
    required this.shares,
    required this.canEdit,
  });
  final String id;
  final String title;
  final int amount;
  final UserSummary paidBy;
  final DateTime spentOn;
  final String? note;
  /// Một lần trả nợ được ghi lại (không phải khoản chi).
  final bool isSettlement;
  final List<ExpenseShare> shares;
  final bool canEdit;

  factory GroupExpense.fromJson(Map<String, dynamic> j) => GroupExpense(
        id: j['id'] as String,
        title: j['title'] as String,
        amount: _i(j['amount']),
        paidBy: _user(j['paidBy']),
        spentOn: _date(j['spentOn']),
        note: j['note'] as String?,
        isSettlement: j['isSettlement'] == true,
        shares: _maps(j['shares']).map(ExpenseShare.fromJson).toList(),
        canEdit: j['canEdit'] == true,
      );
}

/// net > 0: người khác nợ người này; net < 0: người này cần trả.
class ExpenseBalance {
  const ExpenseBalance({required this.user, required this.paid, required this.owed, required this.net, required this.isMember});
  final UserSummary user;
  final int paid;
  final int owed;
  final int net;
  final bool isMember;

  factory ExpenseBalance.fromJson(Map<String, dynamic> j) => ExpenseBalance(
        user: _user(j['user']),
        paid: _i(j['paid']),
        owed: _i(j['owed']),
        net: _i(j['net']),
        isMember: j['isMember'] == true,
      );
}

class ExpenseTransfer {
  const ExpenseTransfer({required this.from, required this.to, required this.amount});
  final UserSummary from;
  final UserSummary to;
  final int amount;
  factory ExpenseTransfer.fromJson(Map<String, dynamic> j) =>
      ExpenseTransfer(from: _user(j['from']), to: _user(j['to']), amount: _i(j['amount']));
}

class GroupExpenses {
  const GroupExpenses({
    required this.groupId,
    required this.groupName,
    required this.total,
    required this.balances,
    required this.transfers,
    required this.expenses,
  });
  final String groupId;
  final String groupName;
  final int total;
  final List<ExpenseBalance> balances;
  final List<ExpenseTransfer> transfers;
  final List<GroupExpense> expenses;

  List<UserSummary> get members => [for (final b in balances) if (b.isMember) b.user];

  factory GroupExpenses.fromJson(Map<String, dynamic> j) => GroupExpenses(
        groupId: j['groupId'] as String,
        groupName: j['groupName'] as String? ?? '',
        total: _i(j['total']),
        balances: _maps(j['balances']).map(ExpenseBalance.fromJson).toList(),
        transfers: _maps(j['transfers']).map(ExpenseTransfer.fromJson).toList(),
        expenses: _maps(j['expenses']).map(GroupExpense.fromJson).toList(),
      );
}

/// Chia đều như backend (ExpenseSplitter.SplitEqually): mỗi người phần nguyên, số đồng lẻ dồn cho những người đầu.
/// Chỉ dùng để xem trước trên form; số chính thức do backend tính.
List<int> splitEqually(int amount, int people) {
  if (people <= 0 || amount <= 0) return const [];
  final base = amount ~/ people;
  final rest = amount % people;
  return [for (var i = 0; i < people; i++) base + (i < rest ? 1 : 0)];
}

// ---------------------------------------------------------------- tóm tắt chuyến đi

class RecapStop {
  const RecapStop({required this.placeId, required this.name, required this.latitude, required this.longitude, required this.checkedInAt, required this.planned});
  final String placeId;
  final String name;
  final double latitude;
  final double longitude;
  final DateTime checkedInAt;
  final bool planned;

  factory RecapStop.fromJson(Map<String, dynamic> j) => RecapStop(
        placeId: j['placeId'] as String,
        name: j['name'] as String,
        latitude: _d(j['latitude']),
        longitude: _d(j['longitude']),
        checkedInAt: _date(j['checkedInAt']),
        planned: j['planned'] == true,
      );
}

class RecapPhoto {
  const RecapPhoto({required this.postId, required this.url});
  final String postId;
  final String url;
  factory RecapPhoto.fromJson(Map<String, dynamic> j) => RecapPhoto(postId: j['postId'] as String, url: j['url'] as String);
}

class TripRecap {
  const TripRecap({
    required this.itineraryId,
    required this.title,
    required this.startDate,
    required this.endDate,
    required this.status,
    required this.plannedStops,
    required this.visitedPlannedStops,
    required this.extraPlaces,
    required this.distanceKm,
    required this.activeDays,
    required this.provinces,
    required this.checkIns,
    required this.photos,
    required this.postCount,
  });
  final String itineraryId;
  final String title;
  final DateTime startDate;
  final DateTime endDate;
  /// notStarted | inProgress | finished
  final String status;
  final int plannedStops;
  final int visitedPlannedStops;
  final int extraPlaces;
  final double distanceKm;
  final int activeDays;
  final List<String> provinces;
  final List<RecapStop> checkIns;
  final List<RecapPhoto> photos;
  final int postCount;

  factory TripRecap.fromJson(Map<String, dynamic> j) => TripRecap(
        itineraryId: j['itineraryId'] as String,
        title: j['title'] as String,
        startDate: _date(j['startDate']),
        endDate: _date(j['endDate']),
        status: '${j['status']}',
        plannedStops: _i(j['plannedStops']),
        visitedPlannedStops: _i(j['visitedPlannedStops']),
        extraPlaces: _i(j['extraPlaces']),
        distanceKm: _d(j['distanceKm']),
        activeDays: _i(j['activeDays']),
        provinces: [for (final p in (j['provinces'] as List? ?? const [])) '$p'],
        checkIns: _maps(j['checkIns']).map(RecapStop.fromJson).toList(),
        photos: _maps(j['photos']).map(RecapPhoto.fromJson).toList(),
        postCount: _i(j['postCount']),
      );
}
