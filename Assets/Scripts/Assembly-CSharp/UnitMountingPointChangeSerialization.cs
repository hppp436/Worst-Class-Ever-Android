using Mirror;

public static class UnitMountingPointChangeSerialization
{
	public static void WriteUnitMountingPointChange(this NetworkWriter writer, UnitMountingPointChange_S2C message)
	{
		writer.WriteVarUInt(message.RequestID);
		writer.WriteVarULong(message.RequesterUID);
		writer.WriteVarULong(message.LocalPlayerUID);
		writer.WriteVarULong(message.UnitUID);
		writer.Write(message.MountingPointDataNet);
		writer.WriteBool(message.DrawerReturnMount.HaveValue);
		if (message.DrawerReturnMount.HaveValue)
		{
			writer.Write(message.DrawerReturnMount);
		}
	}

	public static UnitMountingPointChange_S2C ReadUnitMountingPointChange(this NetworkReader reader)
	{
		return new UnitMountingPointChange_S2C
		{
			RequestID = reader.ReadVarUInt(),
			RequesterUID = reader.ReadVarULong(),
			LocalPlayerUID = reader.ReadVarULong(),
			UnitUID = reader.ReadVarULong(),
			MountingPointDataNet = reader.Read<MountingPointDataNet>(),
			DrawerReturnMount = (reader.ReadBool() ? reader.Read<MountingPointDataNet>() : default(MountingPointDataNet))
		};
	}
}
