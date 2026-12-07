using System;
using System.IO;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Systems;

internal readonly record struct InfiniteWorldWindowSyncState(ActiveWindow? Layout, long Revision, bool Initialized, bool LeftEdgeGenerated, bool RightEdgeGenerated)
{
    private const byte ProtocolVersion = 1;
    public bool IsInfiniteWorld => Layout != null;

    public void Write(BinaryWriter writer)
    {
        writer.Write(ProtocolVersion);
        writer.Write(IsInfiniteWorld);
        if (Layout != null)
        {
            writer.Write(Revision);
            writer.Write(Initialized);
            writer.Write(LeftEdgeGenerated);
            writer.Write(RightEdgeGenerated);
            writer.Write(Layout.Width);
            writer.Write(Layout.Height);
            foreach (long? column in Layout.Columns)
            {
                writer.Write(column.HasValue);
                if (column.HasValue)
                    writer.Write(column.Value);
            }
        }
    }

    public static InfiniteWorldWindowSyncState Read(BinaryReader reader, (int Width, int Height) canvas)
    {
        if (reader.ReadByte() != ProtocolVersion)
            throw new InvalidDataException("Incompatible infinite-world layout protocol.");

        InfiniteWorldWindowSyncState result = default;
        if (reader.ReadBoolean())
        {
            long revision = reader.ReadInt64();
            bool initialized = reader.ReadBoolean();
            bool leftOpen = reader.ReadBoolean();
            bool rightOpen = reader.ReadBoolean();
            int width = reader.ReadInt32();
            int height = reader.ReadInt32();
            if (revision < 0 || width != canvas.Width || height != canvas.Height || width <= 0 || width % ChunkGeometry.DefaultWidth != 0 || height <= 0)
                throw new InvalidDataException("Layout does not match the current world.");

            long?[] columns = new long?[width / ChunkGeometry.DefaultWidth];
            for (int i = 0; i < columns.Length; i++)
                columns[i] = reader.ReadBoolean() ? reader.ReadInt64() : null;
            result = new InfiniteWorldWindowSyncState(new ActiveWindow(columns, height, ChunkGeometry.DefaultWidth), revision, initialized, leftOpen, rightOpen);
        }
        return result;
    }
}
