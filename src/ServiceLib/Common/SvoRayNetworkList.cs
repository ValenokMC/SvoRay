namespace ServiceLib.Common;

/// <summary>
/// Windows' Network List Manager (netlistmgr.h), read only: the category ("Public", "Private",
/// "Domain") of the networks the computer is connected to. Only the vtable slots in front of the
/// ones called are declared.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class SvoRayNetworkList
{
    public const int CategoryPublic = 0;

    private static readonly Guid NetworkListManagerClsid = new("DCB00C01-570F-4A9B-8D69-199FDBA5723B");

    /// <summary>
    /// The category of each connection that reaches the internet, leaving out the adapters
    /// <paramref name="skipAdapter"/> picks.
    /// </summary>
    public static List<int> ReadInternetCategories(Func<Guid, bool> skipAdapter)
    {
        var type = Type.GetTypeFromCLSID(NetworkListManagerClsid, throwOnError: true)!;
        var manager = (INetworkListManager)Activator.CreateInstance(type)!;
        var categories = new List<int>();
        try
        {
            var connections = manager.GetNetworkConnections();
            var one = new INetworkConnection[1];
            while (connections.Next(1, one, out var fetched) == 0 && fetched == 1)
            {
                var connection = one[0];
                try
                {
                    if (!connection.IsConnectedToInternet || skipAdapter(connection.GetAdapterId()))
                    {
                        continue;
                    }
                    var network = connection.GetNetwork();
                    categories.Add(network.GetCategory());
                    Marshal.ReleaseComObject(network);
                }
                finally
                {
                    Marshal.ReleaseComObject(connection);
                }
            }
            Marshal.ReleaseComObject(connections);
        }
        finally
        {
            Marshal.ReleaseComObject(manager);
        }
        return categories;
    }

    [ComImport]
    [Guid("DCB00000-570F-4A9B-8D69-199FDBA5723B")]
    [InterfaceType(ComInterfaceType.InterfaceIsDual)]
    private interface INetworkListManager
    {
        [return: MarshalAs(UnmanagedType.Interface)]
        object GetNetworks(int flags);

        [return: MarshalAs(UnmanagedType.Interface)]
        object GetNetwork(Guid networkId);

        IEnumNetworkConnections GetNetworkConnections();
    }

    [ComImport]
    [Guid("DCB00006-570F-4A9B-8D69-199FDBA5723B")]
    [InterfaceType(ComInterfaceType.InterfaceIsDual)]
    private interface IEnumNetworkConnections
    {
        [return: MarshalAs(UnmanagedType.Interface)]
        object GetNewEnum();

        [PreserveSig]
        int Next(uint count, [Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] INetworkConnection[] items, out uint fetched);
    }

    [ComImport]
    [Guid("DCB00005-570F-4A9B-8D69-199FDBA5723B")]
    [InterfaceType(ComInterfaceType.InterfaceIsDual)]
    private interface INetworkConnection
    {
        INetwork GetNetwork();

        bool IsConnectedToInternet { [return: MarshalAs(UnmanagedType.VariantBool)] get; }

        bool IsConnected { [return: MarshalAs(UnmanagedType.VariantBool)] get; }

        int GetConnectivity();

        Guid GetConnectionId();

        Guid GetAdapterId();
    }

    [ComImport]
    [Guid("DCB00002-570F-4A9B-8D69-199FDBA5723B")]
    [InterfaceType(ComInterfaceType.InterfaceIsDual)]
    private interface INetwork
    {
        [return: MarshalAs(UnmanagedType.BStr)]
        string GetName();

        void SetName([MarshalAs(UnmanagedType.BStr)] string name);

        [return: MarshalAs(UnmanagedType.BStr)]
        string GetDescription();

        void SetDescription([MarshalAs(UnmanagedType.BStr)] string description);

        Guid GetNetworkId();

        int GetDomainType();

        [return: MarshalAs(UnmanagedType.Interface)]
        object GetNetworkConnections();

        void GetTimeCreatedAndConnected(out uint lowCreated, out uint highCreated, out uint lowConnected, out uint highConnected);

        bool IsConnectedToInternet { [return: MarshalAs(UnmanagedType.VariantBool)] get; }

        bool IsConnected { [return: MarshalAs(UnmanagedType.VariantBool)] get; }

        int GetConnectivity();

        int GetCategory();
    }
}
