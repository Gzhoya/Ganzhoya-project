using System;
using System.Windows.Input;

namespace InPro.ViewModels;

public class RelayCommand<T> : ICommand
{
    private readonly Action<T?> _exec;
    public RelayCommand(Action<T?> exec) => _exec = exec;
    public bool CanExecute(object? p) => true;
    public void Execute(object? p) => _exec(p is T t ? t : default);
#pragma warning disable CS0067
    public event EventHandler? CanExecuteChanged;
#pragma warning restore CS0067
}

public class RelayCommand : ICommand
{
    private readonly Action _exec;
    public RelayCommand(Action exec) => _exec = exec;
    public bool CanExecute(object? p) => true;
    public void Execute(object? p) => _exec();
#pragma warning disable CS0067
    public event EventHandler? CanExecuteChanged;
#pragma warning restore CS0067
}
