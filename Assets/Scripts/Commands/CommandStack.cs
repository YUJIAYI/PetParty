using System;
using System.Collections.Generic;

namespace PetParty.Commands
{
    public sealed class CommandStack
    {
        
        readonly List<ICommand> _undo = new List<ICommand>();
        readonly List<ICommand> _redo = new List<ICommand>();

        public int UndoCount => _undo.Count;
        public int RedoCount => _redo.Count;
        public bool CanUndo => UndoCount > 0;
        public bool CanRedo => RedoCount > 0;

        public void Execute(ICommand command)  // Do() 成功 → 入 undo 栈 → 清空 redo
        {
            if (command == null)
            {
                throw new ArgumentException("CommandStack Execute command is null");
            }
            command.Do();
            _undo.Add(command);
            _redo.Clear();
        }

        public bool Undo() // 栈空返回 false；cmd.Undo() → 移到 redo
        {
            if (_undo.Count == 0)
            {
                return false;
            }

            var _ = _undo[^1];
             _.Undo();
             _redo.Add(_);
             _undo.RemoveAt(_undo.Count - 1);

            return true;
        }

        public bool Redo()// 栈空返回 false；cmd.Do() → 移回 undo
        {
            if (_redo.Count == 0)
            {
                return false;
            }
            var _ = _redo[^1];
            _.Do();
            _undo.Add(_);
            _redo.RemoveAt(_redo.Count - 1);
            return true;
        }

        public void Clear()
        {
            _undo.Clear();
            _redo.Clear();
        }
    }
}