using Godot;
using Godot.Collections;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

public partial class Math2D : Node
{
	public const int MapWidth = 120;
	public const int MapHeight = 40;

	public static Array<Vector2I> BresenhamLine(Vector2I start, Vector2I finish)
	{
		int deltaX = Math.Abs(finish.X - start.X);
		int deltaY = Math.Abs(finish.Y - start.Y);
		int stepX = start.X < finish.X ? 1 : -1;
		int stepY = start.Y < finish.Y ? 1 : -1;
		int error = deltaX - deltaY;
		int length = Math.Max(deltaX, deltaY) + 1;
		Vector2I[] points = new Vector2I[length];
		Vector2I currentPoint = start;
		int position = 0;
		while (currentPoint != finish)
		{
			points[position] = currentPoint;
			position += 1;
			int doubledError = 2 * error;
			if (doubledError > -deltaY) {
				error -= deltaY;
				currentPoint.X += stepX;
			}
			if (doubledError < deltaX)
			{
				error += deltaX;
				currentPoint.Y += stepY;
			}
		}
		points[position] = currentPoint;
		Array<Vector2I> result = [.. points];
		return result;
	}

	public static void PathHeapPush(Array<Dictionary> heap, Dictionary entry)
	{
		heap.Add(entry);
		var childIndex = heap.Count - 1;
		while (childIndex > 0)
		{
			var parentIndex = (int)Math.Floor((childIndex - 1) / 2.0);
			if (PathEntryDistance(heap[parentIndex]) <= PathEntryDistance(heap[childIndex]))
			{
				break;
			}
			var parentEntry = heap[parentIndex];
			heap[parentIndex] = heap[childIndex];
			heap[childIndex] = parentEntry;
			childIndex = parentIndex;
		}
	}

	public static Dictionary PathHeapPop(Array<Dictionary> heap)
	{
		var firstEntry = heap[0];
		var lastEntry = heap[heap.Count - 1];
		heap.RemoveAt(heap.Count - 1);
		if (heap.Count == 0)
		{
			return firstEntry;
		}
		heap[0] = lastEntry;
		var parentIndex = 0;
		while (true)
		{
			var leftIndex = parentIndex * 2 + 1;
			var rightIndex = leftIndex + 1;
			if (leftIndex >= heap.Count)
			{
				break;
			}
			var childIndex = leftIndex;
			if (rightIndex < heap.Count && PathEntryDistance(heap[rightIndex]) < PathEntryDistance(heap[leftIndex]))
			{
				childIndex = rightIndex;
			}
			if (PathEntryDistance(heap[parentIndex]) <= PathEntryDistance(heap[childIndex]))
			{
				break;
			}
			var parentEntry = heap[parentIndex];
			heap[parentIndex] = heap[childIndex];
			heap[childIndex] = parentEntry;
			parentIndex = childIndex;
		}
		return firstEntry;
	}

	private static float PathEntryDistance(Dictionary entry)
	{
		return entry.TryGetValue("distance", out Variant distance) ? (float)distance.AsDouble() : 0f;
	}

	private static Godot.Vector2I PathEntryPosition(Dictionary entry)
	{
		return entry.TryGetValue("pos", out Variant pos) ? pos.As<Godot.Vector2I>() : new Godot.Vector2I(0, 0);
	}

	public static Godot.Collections.Dictionary<Godot.Vector2I, bool> ComputeFov(
		Godot.Vector2I observerPos,
		int sightRange,
		bool halvesVision,
		Godot.Collections.Dictionary<Godot.Vector2I, bool> blockedTiles)
	{
		var effectiveSightRange = Mathf.Max(1, sightRange);
		if (halvesVision)
		{
			effectiveSightRange = Mathf.Max(1, Mathf.FloorToInt((float)effectiveSightRange * 0.5));
		}
		var visible = new Godot.Collections.Dictionary<Godot.Vector2I, bool>();
		visible[observerPos] = true;
		var octants = new []
		{
			((1, 0), (0, 1)),
			((0, 1), (1, 0)),
			((0, 1), (-1, 0)),
			((-1, 0), (0, 1)),
			((-1, 0), (0, -1)),
			((0, -1), (-1, 0)),
			((0, -1), (1, 0)),
			((1, 0), (0, -1)),
		};
		var octantResults = new List<Godot.Vector2I>[8];
		var parallelOptions = new ParallelOptions();
		parallelOptions.MaxDegreeOfParallelism = 4;
		Parallel.For(0, 8, parallelOptions, octantIndex =>
		{
			octantResults[octantIndex] = ComputeOctantVisibleTiles(observerPos, effectiveSightRange, octants[octantIndex].Item1, octants[octantIndex].Item2, blockedTiles);
		});
		for (int octantIndex = 0; octantIndex < 8; octantIndex++)
		{
			var octantTiles = octantResults[octantIndex];
			if (octantTiles == null)
			{
				continue;
			}
			for (int tileIndex = 0; tileIndex < octantTiles.Count; tileIndex++)
			{
				visible[octantTiles[tileIndex]] = true;
			}
		}
		return visible;
	}

	private static List<Godot.Vector2I> ComputeOctantVisibleTiles(
		Godot.Vector2I observerPos,
		int effectiveSightRange,
		(int, int) majorAxis,
		(int, int) minorAxis,
		Godot.Collections.Dictionary<Godot.Vector2I, bool> blockedTiles)
	{
		var octantTiles = new List<Godot.Vector2I>();
		var blockedSlopes = new List<Vector2>();
		for (int major = 1; major <= effectiveSightRange; major++)
		{
			var ringWalls = new List<Vector2>();
			for (int minor = 0; minor <= major; minor++)
			{
				var offset = new Godot.Vector2I(majorAxis.Item1 * major + minorAxis.Item1 * minor, majorAxis.Item2 * major + minorAxis.Item2 * minor);
				if (offset.LengthSquared() > effectiveSightRange * effectiveSightRange)
					continue;
				var pos = new Godot.Vector2I(observerPos.X + offset.X, observerPos.Y + offset.Y);
				if (pos.X < 0 || pos.X >= MapWidth || pos.Y < 0 || pos.Y >= MapHeight)
					continue;
				var slopeMin = Mathf.Max(0.0, (float)(minor - 0.5) / (major + 0.5));
				var slopeMax = (float)(minor + 0.5) / (major - 0.5);
				var coveredWidth = 0.0;
				for (int blockedIndex = 0; blockedIndex < blockedSlopes.Count; blockedIndex++)
				{
					var blockedRange = blockedSlopes[blockedIndex];
					if (blockedRange.X >= slopeMax)
					{
						break;
					}
					var overlapStart = Mathf.Max(slopeMin, blockedRange.X);
					var overlapEnd = Mathf.Min(slopeMax, blockedRange.Y);
					if (overlapEnd > overlapStart)
					{
						coveredWidth += overlapEnd - overlapStart;
					}
				}
				var isVisible = coveredWidth < slopeMax - slopeMin - 0.000001;
				if (isVisible)
				{
					octantTiles.Add(pos);
				}
				if (blockedTiles.TryGetValue(pos, out bool blocked) && blocked)
				{
					ringWalls.Add(new Vector2((float)slopeMin, (float)slopeMax));
				}
			}
			blockedSlopes.AddRange(ringWalls);
			blockedSlopes = MergeSlopeRanges(blockedSlopes);
		}
		return octantTiles;
	}

	private static List<Vector2> MergeSlopeRanges(List<Vector2> ranges)
	{
		var merged = new List<Vector2>();
		if (ranges.Count < 2)
		{
			return ranges;
		}
		var sorted = new List<Vector2>(ranges);
		sorted.Sort((a, b) => a.X < b.X ? -1 : (a.X > b.X ? 1 : 0));
		merged.Add(sorted[0]);
		for (int index = 1; index < sorted.Count; index++)
		{
			var current = sorted[index];
			var previous = merged[merged.Count - 1];
			if (current.X <= previous.Y + 0.000001)
			{
				merged[merged.Count - 1] = new Vector2(previous.X, Math.Max(previous.Y, current.Y));
			}
			else
			{
				merged.Add(current);
			}
		}
		return merged;
	}

	public static bool PathTileAllowsMovement(Godot.Vector2I pos, Godot.Collections.Dictionary<Godot.Vector2I, bool> passableTiles, Godot.Collections.Dictionary<Godot.Vector2I, bool> hazardousTiles)
	{
		return passableTiles.TryGetValue(pos, out bool passable) && passable && !hazardousTiles.TryGetValue(pos, out bool hazardous) && !hazardous;
	}

	public static Godot.Collections.Dictionary<Godot.Vector2I, Godot.Vector2I> CreatureSearch(
		Godot.Vector2I sourcePos,
		bool sourceIsPlayer,
		Array<Godot.Vector2I> targets,
		Godot.Collections.Dictionary<Godot.Vector2I, bool> visibleTiles,
		Godot.Collections.Dictionary<Godot.Vector2I, bool> seenTiles,
		Godot.Collections.Dictionary<Godot.Vector2I, bool> creatureTiles,
		Godot.Collections.Dictionary<Godot.Vector2I, bool> passableTiles,
		Godot.Collections.Dictionary<Godot.Vector2I, bool> hazardousTiles,
		Godot.Collections.Dictionary<Godot.Vector2I, float> moveCosts,
		Array<Godot.Vector2I> directions)
	{
		var previous = new Godot.Collections.Dictionary<Godot.Vector2I, Godot.Vector2I>();
		if (sourceIsPlayer && targets.Count > 0 && targets[0] == sourcePos)
		{
			previous[sourcePos] = new Godot.Vector2I(-1, -1);
			return previous;
		}
		var unsettled = new Godot.Collections.Dictionary<Godot.Vector2I, bool>();
		for (int targetIndex = 0; targetIndex < targets.Count; targetIndex++)
		{
			var target = targets[targetIndex];
			if (target == sourcePos)
			{
				continue;
			}
			if (visibleTiles.TryGetValue(target, out bool visible) && visible && creatureTiles.TryGetValue(target, out bool creature) && creature)
			{
				continue;
			}
			if (!PathTileAllowsMovement(target, passableTiles, hazardousTiles))
			{
				continue;
			}
			unsettled[target] = true;
		}
		var distance = new Godot.Collections.Dictionary<Godot.Vector2I, float>();
		distance[sourcePos] = 0f;
		var frontier = new Array<Dictionary>();
		var startEntry = new Dictionary();
		startEntry["pos"] = sourcePos;
		startEntry["distance"] = 0f;
		PathHeapPush(frontier, startEntry);
		var settled = new Godot.Collections.Dictionary<Godot.Vector2I, bool>();
		while (frontier.Count > 0)
		{
			var entry = PathHeapPop(frontier);
			var pos = PathEntryPosition(entry);
			float currentDistance;
			entry.TryGetValue("distance", out Variant entryDistance);
			currentDistance = (float)entryDistance.AsDouble();
			if (currentDistance > distance[pos])
			{
				continue;
			}
			if (settled.TryGetValue(pos, out bool alreadySettled) && alreadySettled)
			{
				continue;
			}
			settled[pos] = true;
			unsettled.Remove(pos);
			if (unsettled.Count == 0)
			{
				return previous;
			}
			for (int directionIndex = 0; directionIndex < directions.Count; directionIndex++)
			{
				var direction = directions[directionIndex];
				var nextPos = new Godot.Vector2I(pos.X + direction.X, pos.Y + direction.Y);
				if (nextPos.X < 0 || nextPos.X >= MapWidth || nextPos.Y < 0 || nextPos.Y >= MapHeight)
				{
					continue;
				}
				if (!seenTiles.TryGetValue(nextPos, out bool seen) || !PathTileAllowsMovement(nextPos, passableTiles, hazardousTiles))
				{
					continue;
				}
				var diagonal = direction.X != 0 && direction.Y != 0;
				if (diagonal)
				{
					var sideX = new Godot.Vector2I(nextPos.X, pos.Y);
					var sideY = new Godot.Vector2I(pos.X, nextPos.Y);
					if (!seenTiles.TryGetValue(sideX, out bool seenSideX) || !seenSideX)
					{
						continue;
					}
					if (!seenTiles.TryGetValue(sideY, out bool seenSideY) || !seenSideY)
					{
						continue;
					}
					var sideXAllows = PathTileAllowsMovement(sideX, passableTiles, hazardousTiles);
					var sideYAllows = PathTileAllowsMovement(sideY, passableTiles, hazardousTiles);
					if (!sideXAllows && !sideYAllows)
					{
						continue;
					}
				}
				float moveCost = moveCosts.TryGetValue(nextPos, out float mc) ? mc : 1f;
				float nextDistance = currentDistance + (diagonal ? 1.5f : 1f) * moveCost;
				if (!distance.TryGetValue(nextPos, out float knownDistance) || nextDistance < knownDistance)
				{
					distance[nextPos] = nextDistance;
					previous[nextPos] = pos;
					var nextEntry = new Dictionary();
					nextEntry["pos"] = nextPos;
					nextEntry["distance"] = nextDistance;
					PathHeapPush(frontier, nextEntry);
				}
			}
		}
		return previous;
	}

	public static Godot.Collections.Dictionary<Godot.Vector2I, Godot.Vector2I> PlayerPathTo(
		Godot.Vector2I target,
		Godot.Vector2I playerPos,
		Godot.Collections.Dictionary<Godot.Vector2I, bool> visibleTiles,
		Godot.Collections.Dictionary<Godot.Vector2I, bool> seenTiles,
		Godot.Collections.Dictionary<Godot.Vector2I, bool> creatureTiles,
		Godot.Collections.Dictionary<Godot.Vector2I, bool> passableTiles,
		Godot.Collections.Dictionary<Godot.Vector2I, bool> hazardousTiles,
		Godot.Collections.Dictionary<Godot.Vector2I, float> moveCosts)
	{
		var targets = new Array<Godot.Vector2I>();
		targets.Add(target);
		var directions = new Array<Godot.Vector2I>();
		directions.Add(new Godot.Vector2I(0, 1));
		directions.Add(new Godot.Vector2I(1, 0));
		directions.Add(new Godot.Vector2I(1, 1));
		directions.Add(new Godot.Vector2I(0, -1));
		directions.Add(new Godot.Vector2I(-1, 0));
		directions.Add(new Godot.Vector2I(-1, -1));
		directions.Add(new Godot.Vector2I(-1, 1));
		directions.Add(new Godot.Vector2I(1, -1));
		return CreatureSearch(playerPos, true, targets, visibleTiles, seenTiles, creatureTiles, passableTiles, hazardousTiles, moveCosts, directions);
	}
}
