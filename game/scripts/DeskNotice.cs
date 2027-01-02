using System;
using System.Collections.Generic;
using AirportSim;
using Godot;

namespace AirportGame;

/// <summary>A small note that drops out of today's timeline when the front desk books a flight by itself. It points at the flight, and a click opens the schedule there.</summary>
public partial class FieldHud
{
    const float NoticeStays = 5; PanelContainer noticeBox = null!; Label noticeText = null!; readonly List<Trip> deskTook = []; float noticeLeft, noticeX = -1; bool noticed;
    /// <summary>The flight the note is about. It lights up on the timeline.</summary>
    Trip? Noticed => noticed && deskTook.Count > 0 ? deskTook[^1] : null;

    internal string DeskSays => noticed ? noticeText.Text : ""; internal Vector2 DeskAt => noticeBox.GetGlobalRect().GetCenter() * GetViewport().GetScreenTransform().Scale;

    void MakeDeskNotice()
    {
        noticeText = Ui.Text("", 14); noticeBox = Ui.Glass(new PanelContainer { Visible = false, MouseDefaultCursorShape = Control.CursorShape.PointingHand, TooltipText = "Open Schedule" }); noticeBox.Name = "DeskNotice"; root.AddChild(noticeBox);
        var icon = new TextureRect { Texture = Pictures.Icon("schedule"), CustomMinimumSize = new(17, 17), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, Modulate = Ui.Good }; var row = Row(icon, noticeText); noticeBox.AddChild(row); foreach (var c in new Control[] { icon, noticeText, row }) c.MouseFilter = Control.MouseFilterEnum.Ignore;
        noticeBox.GuiInput += e => { if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } && Noticed is { } t) { noticeLeft = 0; Open(FieldWindow.Schedule); if ((int)(t.Moves[0].At / 1440) > (int)(A.Now / 1440)) ShowTomorrow(); PickFlight(t); noticeBox.AcceptEvent(); } };
        A.DeskBooked = Took;
    }
    /// <summary>Several bookings close together share one note.</summary>
    void Took(Trip t)
    {
        if (noticeLeft <= 0) { deskTook.Clear(); noticeX = -1; if (Sounds.RequestPop) Sounds.Play(Sound.Drop, 1.5f); } deskTook.Add(t); noticeLeft = NoticeStays;
        noticeText.Text = deskTook.Count == 1 ? $"Front desk booked {t.Name} {A.When(t.Moves[0].At)}" : $"Front desk booked {deskTook.Count} flights"; noticeBox.ResetSize();
    }
    void ShowDeskNotice(float delta)
    {
        noticeLeft -= MathF.Min(delta, 0.05f); if (noticed && noticeBox.IsVisibleInTree() && noticeBox.GetGlobalRect().HasPoint(noticeBox.GetGlobalMousePosition())) noticeLeft = MathF.Max(noticeLeft, 1);
        noticed = noticeLeft > 0 && open == FieldWindow.None; Ui.Reveal(noticeBox, noticed, new(0, -12), 0.24f); if (!noticeBox.Visible || deskTook.Count == 0) return;
        float goal = Math.Clamp(today.Position.X + today.PlaceOf(deskTook[^1].Moves[0].At) - noticeBox.Size.X / 2, today.Position.X, MathF.Max(today.Position.X, today.Position.X + today.Size.X - noticeBox.Size.X)); noticeX = noticeX < 0 ? goal : Mathf.Lerp(noticeX, goal, 1 - MathF.Exp(-delta * 10));
        noticeBox.Position = new(MathF.Round(noticeX), messageBox.Visible ? messageBox.Position.Y + messageBox.Size.Y + 6 : today.Position.Y + today.Size.Y + 6);
    }
}
