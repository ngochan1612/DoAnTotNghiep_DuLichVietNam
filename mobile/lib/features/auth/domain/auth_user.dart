class AuthUser {
  const AuthUser({
    required this.id,
    required this.email,
    required this.fullName,
    this.avatarUrl,
    this.roles = const [],
  });

  final String id;
  final String email;
  final String fullName;
  final String? avatarUrl;
  final List<String> roles;

  bool get isAdmin => roles.contains('Admin');

  AuthUser copyWith({String? fullName, String? Function()? avatarUrl}) => AuthUser(
        id: id,
        email: email,
        fullName: fullName ?? this.fullName,
        avatarUrl: avatarUrl != null ? avatarUrl() : this.avatarUrl,
        roles: roles,
      );

  factory AuthUser.fromJson(Map<String, dynamic> j) => AuthUser(
        id: j['id'] as String,
        email: j['email'] as String,
        fullName: j['fullName'] as String? ?? '',
        avatarUrl: j['avatarUrl'] as String?,
        roles: (j['roles'] as List?)?.map((e) => '$e').toList() ?? const [],
      );
}

/// Trạng thái phiên: đã đăng nhập (có [user]), đang xem với tư cách khách, hoặc chưa đăng nhập.
class AuthState {
  const AuthState._({this.user, this.isGuest = false});

  const AuthState.signedOut() : this._();
  const AuthState.guest() : this._(isGuest: true);
  const AuthState.signedIn(AuthUser user) : this._(user: user);

  final AuthUser? user;
  final bool isGuest;

  bool get isSignedIn => user != null;

  /// Đã vào được app (đăng nhập hoặc khách).
  bool get canBrowse => isSignedIn || isGuest;
}
