namespace YelG.Model.Enums
{
    /// <summary>Where an employee works during one attendance period (the order is the order on the screen).</summary>
    public enum WorkPlaceKind
    {
        Office = 0,

        /// <summary>An assignment at one of the companies in YelG Lens.</summary>
        ClientCompany = 1,

        /// <summary>An assignment anywhere else (a bank, a government office…); its name is typed in.</summary>
        OtherDestination = 2,

        Home = 3
    }

    public enum AttendanceState
    {
        /// <summary>Checked in today and not out yet.</summary>
        Open = 0,

        Closed = 1,

        /// <summary>The day ended without a check-out; an Admin corrects it.</summary>
        Incomplete = 2
    }
}
