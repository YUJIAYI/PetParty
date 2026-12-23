using System;

namespace PetParty.Commands
{
    // CompositeCommand.cs —— 多选一步：Do 正序 / Undo 逆序
    public sealed class CompositeCommand : ICommand
    {
        readonly ICommand[] _children;

        public CompositeCommand(params ICommand[] children)  // 至少 1 条；空参数抛异常
        {
            if (children == null || children.Length < 1)
            {
                throw new ArgumentException("CompositeCommand children error");
            }

            _children = children;
        } 
        public void Do() { for (int i = 0; i < _children.Length; i++) _children[i].Do(); }
        public void Undo() { for (int i = _children.Length - 1; i >= 0; i--) _children[i].Undo(); }
    }
}