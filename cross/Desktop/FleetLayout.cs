using System;
using System.Collections.Generic;
using System.Drawing;

namespace RalseiPet;

internal readonly record struct FleetTarget(bool Grouped, Point Target, Rectangle Bounds, int Facing = 0, double Bob = 0,
    int Count = 0, int Index = 0, int Columns = 0);

// Calculate the expensive parts once per frame, then advance spring links from
// head to tail so each can follow its predecessor's actual position.
internal sealed class FleetLayout
{
    readonly HoverRing ring = new();
    readonly RingHeading heading = new();
    readonly List<PetSession> line = new();
    int scale, lastRevision, looseColumns;
    Rectangle work;
    Point cursor;
    InteractionConfig options;
    FollowStyle style;
    double phase;

    public void SetMembers(IEnumerable<PetSession> members)
    {
        line.Clear();
        line.AddRange(members);
    }

    public void Prepare(SpriteBank sprites, Point cursor, Rectangle work,
        FollowStyle style, InteractionConfig options, double now)
    {
        this.cursor = cursor;
        this.work = work;
        this.options = options;
        this.style = style;
        if (line.Count < 2) return;
        scale = 1;
        double sum = 0;
        for (int i = 0; i < line.Count; i++)
        {
            var member = line[i];
            sum += member.Feet.X;
            scale = Math.Max(scale, member.State.scale);
            if (style == FollowStyle.Path)
                ring.SetMember(i, sprites.HoverBounds(member.State.form), member.State.scale);
        }
        if (style == FollowStyle.Direct)
            looseColumns = FollowFormation.LooseColumns(work, line.Count, scale);
        if (style == FollowStyle.Spring)
            line[0].Tracker?.SetSpringFleetGeometry(line.Count, sum / line.Count,
                FollowFormation.SpringSpacing(scale, options.followGap), line[0].Work.Width);
        if (style == FollowStyle.Path)
        {
            heading.Track(cursor);
            phase = now * Math.Tau / options.followPathBobPeriodSeconds;
        }
    }

    public FleetTarget Target(int index)
    {
        if (line.Count < 2) return default;
        var member = line[index];
        int zoom = member.State.scale;
        var bounds = Walking.Bounds(work, zoom);
        Point target;
        int columns = 0;
        switch (style)
        {
            case FollowStyle.Path:
                target = ring.Slot(heading, work, index, line.Count, options);
                if (lastRevision != ring.Revision)
                {
                    lastRevision = ring.Revision;
                    foreach (var pet in line) pet.Tracker?.ChangePathSlot(pet.Feet);
                }
                return new(true, target, bounds, heading.TravelFacing, ring.BobOffset(index, phase));
            case FollowStyle.Spring:
                if (index == 0) return default;
                var head = line[0];
                var previous = line[index - 1];
                Point delta = FollowFormation.SpringLinkOffset(head.Feet, head.Work, scale, index, line.Count,
                    -head.Heading, options.followGap);
                bounds = Walking.Bounds(previous.Work, zoom);
                target = Walking.Clamp(new Point(previous.Feet.X + delta.X, previous.Feet.Y + delta.Y), bounds);
                break;
            default:
                target = new Point(cursor.X, cursor.Y + 20 * zoom);
                columns = looseColumns;
                FollowFormation.LooseSlot(cursor, work, line.Count, index, scale, ref target, ref bounds, columns);
                break;
        }
        return new(true, target, bounds, Count: line.Count, Index: index, Columns: columns);
    }
}
