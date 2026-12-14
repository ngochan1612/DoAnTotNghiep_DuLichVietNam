namespace TourV.Domain.Common;

/// <summary>Who can see a post, check-in, share... (TK05): everyone, my followers, only me.</summary>
public enum Visibility : byte { Public = 0, Followers = 1, Private = 2 }
