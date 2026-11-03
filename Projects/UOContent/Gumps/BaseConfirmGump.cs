using Server.Network;

namespace Server.Gumps
{
    public class BaseConfirmGump : Gump
    {
        public BaseConfirmGump() : base(120, 50)
        {
            Closable = false;
            Disposable = true;
            Draggable = true;
            Resizable = false;

            AddPage(0);

            AddBackground(0, 0, 348, 262, 0xE10);
            AddAlphaRegion(0, 0, 348, 262);
            AddImage(333, 2, 0x2716);
            AddImage(315, 248, 0x2716);
            AddImage(2, 248, 0x2716);
            AddImage(2, 2, 0x2716);
            AddHtmlLocalized(25, 25, 200, 20, TitleNumber, 0x7D00);
            AddImageTiled(25, 40, 245, 4, 0x23C5);
            AddHtmlLocalized(25, 55, 300, 120, LabelNumber, 0x7FFF);

            AddRadio(25, 175, 0x25F8, 0x25FB, true, (int)Buttons.Break);
            AddRadio(25, 210, 0x25F8, 0x25FB, false, (int)Buttons.Close);

            AddHtmlLocalized(60, 180, 280, 20, 1074976, 0x7FFF);
            AddHtmlLocalized(60, 215, 280, 20, 1074977, 0x7FFF);

            AddButton(265, 220, 0xF7, 0xF8, (int)Buttons.Confirm);
        }

        public virtual int TitleNumber // <center>Warning!</center>
            => 1075083;

        public virtual int LabelNumber // Are you sure you wish to select this?
            => 1074975;

        public override void OnResponse(NetState state, in RelayInfo info)
        {
            if (info.ButtonID == (int)Buttons.Confirm)
            {
                if (info.IsSwitched((int)Buttons.Break))
                {
                    Confirm(state.Mobile);
                }
                else
                {
                    Refuse(state.Mobile);
                }
            }
        }

        public virtual void Confirm(Mobile from)
        {
        }

        public virtual void Refuse(Mobile from)
        {
        }

        private enum Buttons
        {
            Close,
            Break,
            Confirm
        }
    }
}
