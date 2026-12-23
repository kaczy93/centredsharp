using System.Numerics;
using CentrED.Client;
using CentrED.Utils;
using Hexa.NET.ImGui;
using static CentrED.CentrED;
using static CentrED.LangEntry;

namespace CentrED.UI.Windows;

public class ChatWindow : Window
{
    private record struct ChatMessage(string User, string Message, DateTime Time);
    public ChatWindow()
    {
        App.Client.ChatMessage += (user, message) =>
        {
            ChatMessages.Add(new ChatMessage(user, message, DateTime.Now));
            _scrollToBottom = true;
            if (!IsOpen.Value)
            {
                _unreadMessages = true;
            }
        };
        App.Client.Disconnected += () => ChatMessages.Clear();
        App.Client.ClientConnected += user => ChatMessages.Add(new ChatMessage(user, App.Lang.Get(CONNECTED), DateTime.Now));
        App.Client.ClientDisconnected += user => ChatMessages.Add(new ChatMessage(user, App.Lang.Get(DISCONNECTED), DateTime.Now));
    }
    
    public override string Name => App.Lang.Get(CHAT_WINDOW) + (_unreadMessages ? $"({App.Lang.Get(NEW_MESSAGES)})" : "") + "###Chat";

    public override void OnShow()
    {
        _unreadMessages = false;
    }

    private bool _unreadMessages;
    private List<ChatMessage> ChatMessages = new();
    private bool _scrollToBottom = true;
    
    private string _chatInput = "";
    protected override void InternalDraw()
    {
        var users = App.Client.Users;
        
        var maxNameSize = users.Count == 0 ? 0 : App.Client.Users.Max(s => ImGui.CalcTextSize(s).X);
        if(ImGui.BeginChild("Client List", new Vector2(Math.Max(150, maxNameSize), 0), ImGuiChildFlags.Borders))
        {
            ImGui.Text(App.Lang.Get(USERS));
            ImGui.Separator();
            foreach (var client in users.OrderByName())
            {
                ImGui.Selectable(client);
                if (client == App.Client.Username)
                {
                    ImGui.SameLine();
                    ImGui.TextDisabled("(" + App.Lang.Get(YOU) + ")");
                    continue;
                }
                if (ImGui.IsItemHovered() && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left))
                {
                    App.Client.Send(new GotoClientPosPacket(client));
                }
                if (ImGui.IsItemHovered() && ImGui.IsMouseClicked(ImGuiMouseButton.Right))
                {
                    ImGui.OpenPopup($"{client}Popup");
                }
                if (ImGui.BeginPopup($"{client}Popup"))
                {
                    if (ImGui.Button($"{App.Lang.Get(GO_TO)}##{client}"))
                    {
                        App.Client.Send(new GotoClientPosPacket(client));
                    }
                    ImGui.EndPopup();
                }
            }
        }
        ImGui.EndChild();
        ImGui.SameLine();
        
        ImGui.BeginGroup();
        ImGui.Text(App.Lang.Get(CHAT));
        ImGui.Separator();
        if (!App.Client.Running)
        {
            ImGui.TextDisabled(App.Lang.Get(NOT_CONNECTED));    
        }
        else
        {
            var sendButtonSize = ImGui.CalcTextSize(App.Lang.Get(SEND) + "  ") + ImGui.GetStyle().FramePadding * 2;
            var inputPosY = ImGui.GetWindowSize().Y - ImGui.GetStyle().WindowPadding.Y - sendButtonSize.Y;

            var availSpace = ImGui.GetContentRegionAvail();
            var childSpace = availSpace with { Y = availSpace.Y - sendButtonSize.Y - ImGui.GetStyle().WindowPadding.Y};
            if(ImGui.BeginChild("Chat", childSpace))
            {
                foreach (var message in ChatMessages)
                {
                    ImGui.TextUnformatted($"{message.Time:T}[{message.User}]: {message.Message}");
                }
                ImGui.Dummy(Vector2.One);
                if (_scrollToBottom)
                {
                    ImGui.SetScrollHereY(1.0f);
                    _scrollToBottom = false;
                }
            }
            ImGui.EndChild();

            ImGui.SetCursorPosY(inputPosY);
            ImGui.PushItemWidth(ImGui.GetContentRegionAvail().X - sendButtonSize.X - ImGui.GetStyle().ItemSpacing.X);
            // Enter sends only while typing here, not when it's pressed in another window
            var enterPressed = ImGui.InputText("##ChatInput", ref _chatInput, 256, ImGuiInputTextFlags.EnterReturnsTrue);
            if (enterPressed)
                ImGui.SetKeyboardFocusHere(-1);
            ImGui.SameLine();
            if ((ImGui.Button(App.Lang.Get(SEND), sendButtonSize) || enterPressed) && !string.IsNullOrWhiteSpace(_chatInput))
            {
                App.Client.Send(new ChatMessagePacket(_chatInput));
                _chatInput = "";
            }
        }
        ImGui.EndGroup();
    }
}