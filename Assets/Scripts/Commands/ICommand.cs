namespace PetParty.Commands
{
    public interface ICommand
    {
        void Do();
        void Undo();
    }
}