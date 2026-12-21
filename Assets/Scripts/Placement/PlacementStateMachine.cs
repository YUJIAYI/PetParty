namespace PetParty.Placement
{
    public enum PlacementState
    {
        Idle = 0, 
        Placing, 
        Dragging, 
        Selected
    }

    /// <summary>放置流程状态机：只做状态转移，不读 Input、不碰 RoomModel/场景。</summary>
    public sealed class PlacementStateMachine
    {
        public PlacementState State { get; private set; } = PlacementState.Idle;
        public int SelectedInstanceId { get; private set; }

        /// <summary>Idle/Selected → Placing。</summary>
        public bool TryStartPlacing()
        {
            if (State != PlacementState.Idle && State != PlacementState.Selected)
            {
                return false;
            }

            State = PlacementState.Placing;
            SelectedInstanceId = 0;
            return true;
        }

        /// <summary>Placing → Dragging。</summary>
        public bool TryPointerDown()
        {
            if (State != PlacementState.Placing)
            {
                return false;
            }

            State = PlacementState.Dragging;
            return true;
        }

        /// <summary>Dragging → Selected(commit=true, 记 id) / Placing(commit=false, 丢弃)。</summary>
        public bool TryPointerUp(bool committed, int instanceId = 0)
        {
            if (State != PlacementState.Dragging)
            {
                return false;
            }

            if (committed)
            {
                SelectedInstanceId = instanceId;
                State = PlacementState.Selected;
            }
            else
            {
                SelectedInstanceId = 0;
                State = PlacementState.Placing;
            }

            return true;
        }

        /// <summary>Placing/Dragging/Selected → Idle；Idle 下返回 false。</summary>
        public bool TryCancel()
        {
            if (State == PlacementState.Idle)
            {
                return false;
            }

            SelectedInstanceId = 0;
            State = PlacementState.Idle;
            return true;
        }

        /// <summary>Idle → Selected（保留给以后选中已有家具用）。</summary>
        public bool TrySelect(int instanceId)
        {
            if (State == PlacementState.Idle)
            {
                SelectedInstanceId = instanceId;
                State = PlacementState.Selected;
                return true;
            }

            return false;
        }

        /// <summary>Selected → Idle。</summary>
        public bool TryDeselect()
        {
            if (State == PlacementState.Selected)
            {
                SelectedInstanceId = 0;
                State = PlacementState.Idle;
                return true;
            }
            return false;
        }
    }
}