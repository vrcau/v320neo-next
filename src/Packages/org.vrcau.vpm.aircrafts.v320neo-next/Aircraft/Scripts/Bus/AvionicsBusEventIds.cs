namespace VAU.V320NeoNext.Runtime.Bus
{
    public enum AvionicsBusLocalEventIds
    {
        Count
    }

    public enum AvionicsBusOwnerEventIds
    {
        V32NN_Event_FCU_PullHeading,
        V32NN_Event_FCU_PushHeading,
        V32NN_Event_FCU_PullAltitude,
        V32NN_Event_FCU_PushAltitude,
        V32NN_Event_FCU_PullVerticalSpeed,
        V32NN_Event_FCU_PushVerticalSpeed,
        V32NN_Event_FCU_PullSpeed,
        V32NN_Event_FCU_PushSpeed,
        V32NN_Event_FCU_ToggleTrkFpa,
        V32NN_Event_FCU_PressAp1,
        V32NN_Event_FCU_PressAp2,
        V32NN_Event_FCU_PressLoc,
        V32NN_Event_FCU_PressAppr,
        V32NN_Event_FCU_PressExped,
        V32NN_Event_AutoFlight_DisconnectAp,
        V32NN_Event_AutoThrust_Toggle,

        Count
    }
}
