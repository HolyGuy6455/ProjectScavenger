using System;
using System.Collections.Generic;
using Scavenger.Network.DTOs;

namespace Scavenger.RedDot
{
    public enum RedDotCategory
    {
        None = 0,
        Quest = 1,
        Story = 2,
        Shop = 3,
        Mail = 4,
        Notice = 5,
        Profile = 6,
        Friend = 7
    }

    public static class QuestRedDotGroup
    {
        public const int All = 0;
        public const int Daily = 1;
        public const int Weekly = 2;
        public const int Main = 3;

        public static int FromCycleType(QuestCycleType cycleType)
        {
            return cycleType switch
            {
                QuestCycleType.DAILY => Daily,
                QuestCycleType.WEEKLY => Weekly,
                QuestCycleType.MAIN => Main,
                _ => All
            };
        }
    }

    [Serializable]
    public readonly struct RedDotNodeKey : IEquatable<RedDotNodeKey>
    {
        public readonly RedDotCategory Category;
        public readonly int GroupId;
        public readonly int TargetId;

        public RedDotNodeKey(RedDotCategory category, int groupId = 0, int targetId = 0)
        {
            Category = category;
            GroupId = groupId;
            TargetId = targetId;
        }

        public static RedDotNodeKey ForCategory(RedDotCategory category)
            => new RedDotNodeKey(category, 0, 0);

        public static RedDotNodeKey ForGroup(RedDotCategory category, int groupId)
            => new RedDotNodeKey(category, groupId, 0);

        public static RedDotNodeKey ForTarget(RedDotCategory category, int groupId, int targetId)
            => new RedDotNodeKey(category, groupId, targetId);

        public bool Equals(RedDotNodeKey other)
            => Category == other.Category && GroupId == other.GroupId && TargetId == other.TargetId;

        public override bool Equals(object obj)
            => obj is RedDotNodeKey other && Equals(other);

        public override int GetHashCode()
            => HashCode.Combine((int)Category, GroupId, TargetId);

        public static bool operator ==(RedDotNodeKey left, RedDotNodeKey right) => left.Equals(right);
        public static bool operator !=(RedDotNodeKey left, RedDotNodeKey right) => !left.Equals(right);

        public override string ToString() => $"{Category}:{GroupId}:{TargetId}";
    }

    public interface IRedDotEvaluator
    {
        RedDotCategory Category { get; }
        void Evaluate(IDictionary<RedDotNodeKey, int> leafCounts);
    }
}
