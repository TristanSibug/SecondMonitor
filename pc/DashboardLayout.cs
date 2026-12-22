using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

partial class MainForm
{
    int D(int value) => LogicalToDeviceUnits(value);

    void SelectPage(Page target)
    {
        page = target;
        scrolling = false;
        scroll.Reset(0);
        offset = 0;
        foreach (var tab in tabs) tab.Selected = tab == tabs[(int)target];
        dashboard.SuspendLayout();
        overview.Visible = target == Page.Overview;
        advanced.Visible = target != Page.Overview;
        video.Visible = streaming.Visible = target == Page.Video;
        input.Visible = audio.Visible = target == Page.Input;
        startup.Visible = tabletPower.Visible = connection.Visible = target == Page.Startup;
        LayoutPage();
        dashboard.ResumeLayout(true);
    }

    void LayoutHeader()
    {
        int right = header.Width-D(18), action = right-D(168);
        startButton.SetBounds(action,D(18),D(168),D(40));
        stopButton.Bounds = startButton.Bounds;
        tools.SetBounds(action-D(170),D(18),D(160),D(40));
        bool hasTablet = tabletLabel.Text.Length != 0;
        statusLabel.SetBounds(D(40),D(hasTablet ? 10 : 23),tools.Left-D(48),D(30));
        tabletLabel.SetBounds(D(20),D(41),tools.Left-D(28),D(24));
        tabletLabel.Visible = hasTablet;
        header.Invalidate();
    }

    void LayoutPage()
    {
        if (WindowState == FormWindowState.Minimized || IsDisposed || Disposing) return;
        int width = ClientSize.Width;
        int gutter = D(16), top = D(76), bottom = ClientSize.Height-D(56);
        header.SetBounds(0,0,width,top);
        LayoutHeader();
        footer.SetBounds(0,bottom,width,D(56));
        logToggle.SetBounds(gutter,D(10),D(116),D(36));
        dark.SetBounds(width-gutter-D(132),D(10),D(132),D(36));
        checkSetupButton.SetBounds(dark.Left-D(116),D(10),D(106),D(36));
        monitorToggleButton.SetBounds(checkSetupButton.Left-D(172),D(10),D(164),D(36));
        logPreview.SetBounds(logToggle.Right+D(6),D(10),Math.Max(0,monitorToggleButton.Left-logToggle.Right-D(18)),D(36));
        logPreview.Visible = logPreview.Width > D(85);
        if (logSection.Visible)
        {
            bottom -= logSection.Height+D(12);
            logSection.SetBounds(gutter,bottom,width-2*gutter,logSection.Height);
        }

        // Keep the same controls and keyboard order when the sidebar becomes a tab strip.
        bool side = width >= D(952);
        int left = side ? D(184) : 0;
        int strip = side ? 0 : D(54);
        navigation.SetBounds(0,top,side ? left : width,side ? bottom-top : strip);
        int tabWidth = side ? left-D(20) : (width-D(16))/tabs.Length;
        for (int i=0;i<tabs.Length;i++)
        {
            var tab = tabs[i];
            tab.CenterText = !side && tabWidth < D(162);
            tab.SetBounds(side ? D(10) : D(8)+tabWidth*i,side ? D(16+i*46) : D(6),tabWidth,D(40));
        }
        viewport.SetBounds(left,top+strip,width-left,bottom-top-strip);
        rail.SetBounds(viewport.Width-D(14),0,D(14),viewport.Height);
        int available = Math.Min(D(1060),viewport.Width-2*gutter);
        int height = page == Page.Overview ? LayoutOverview(available) : LayoutPreferences(available);
        dashboard.SetBounds((viewport.Width-available)/2,gutter-offset,available,height);
        (page == Page.Overview ? overview : advanced).Bounds = dashboard.ClientRectangle;
        SetOffset(offset);
    }

    // Row coordinates are in device pixels. Scale constants only once, at the boundary.
    void Field(Control field, int top, int labelWidth, int end, int numberWidth = 106)
    {
        var label = fieldLabels[field];
        int x = D(16);
        label.SetBounds(x,top,labelWidth,D(34));
        x += labelWidth;
        if (field is NumericUpDown)
            field.Parent.SetBounds(x,top,D(numberWidth),D(34));
        else field.SetBounds(x,top,end-x,D(34));
    }

    int LayoutOverview(int width)
    {
        int pad = D(16);
        bool wide = width >= D(732);
        int left = wide ? Math.Max(D(404),(width-pad)*55/100) : width;
        int right = wide ? width-left-pad : width;
        int height = Math.Clamp(viewport.Height-2*pad,D(454),D(556));
        int mapHeight = height-D(220)-pad;
        layoutCard.SetBounds(0,0,left,mapHeight);
        displayHint.SetBounds(left-D(196),D(10),D(180),D(28));
        map.SetBounds(pad,D(48),left-2*pad,mapHeight-D(64));
        basic.SetBounds(0,mapHeight+pad,left,D(220));
        lockedNotice.SetBounds(left-D(186),D(10),D(170),D(28));
        int end = left-pad;
        int label = D(104);
        refreshButton.SetBounds(end-D(78),D(46),D(78),D(34));
        applyResButton.SetBounds(refreshButton.Left,D(89),D(78),D(34));
        Field(monitorBox,D(46),label,refreshButton.Left-D(6));
        Field(resolutionBox,D(89),label,applyResButton.Left-D(6));
        Field(fpsBox,D(132),label,end,86);
        Field(quality,D(175),label,end);
        int gap = D(5);
        int chip = Math.Min(D(50),(end-fpsBox.Parent.Right-4*gap)/4);
        for (int i=0;i<rates.Length;i++)
            rates[i].SetBounds(fpsBox.Parent.Right+gap+i*(chip+gap),D(132),chip,D(34));

        int x = wide ? left+pad : 0, y = wide ? 0 : height+pad;
        int panelHeight = wide ? height : D(404);
        performance.SetBounds(x,y,right,panelHeight);
        summary.Bounds = performance.Bounds;
        for (int i=0;i<summaryValues.Length;i++)
            Field(summaryValues[i],D(56+i*46),D(118),right-pad);
        summaryHint.SetBounds(pad,D(298),right-2*pad,D(68));
        return y+panelHeight;
    }

    int LayoutPreferences(int width)
    {
        int pad = D(16);
        bool wide = width >= D(732);
        int left = wide ? (width-pad)/2 : width;
        int right = wide ? width-pad-left : width;
        DashboardCard first = page == Page.Video ? video : page == Page.Input ? input : startup;
        DashboardCard second = page == Page.Video ? streaming : page == Page.Input ? audio : tabletPower;
        const int compactRow = 47, groupGap = 4, heading = 46, bottom = 12;
        int powerHeight = D(heading+4*compactRow+groupGap+bottom);
        int connectionHeight = D(heading+2*compactRow+bottom);
        int height = page == Page.Startup ? powerHeight+pad+connectionHeight : D(376);
        first.SetBounds(0,0,left,height);
        int x = wide ? left+pad : 0, y = wide ? 0 : height+pad;
        second.SetBounds(x,y,right,page == Page.Startup ? powerHeight : height);

        void Switches(DashboardCard card, int step, CheckBox newGroup = null)
        {
            int top = heading;
            foreach (var option in card.Controls.OfType<DashboardCheck>())
            {
                if (option == newGroup)
                {
                    card.DividerY = D(top+groupGap/2);
                    top += groupGap;
                }
                // Scale both edges so adjacent rows never overlap at fractional DPI.
                option.SetBounds(pad,D(top),card.Width-2*pad,D(top+step)-D(top));
                top += step;
            }
        }
        switch (page)
        {
            case Page.Video:
                Switches(streaming,78,fallback);
                // Full-width dropdowns keep the encoder and capture names readable.
                int i = 0;
                foreach (var field in new[]{encoderBox,captureBox})
                {
                    int top = D(44+70*i++);
                    fieldLabels[field].SetBounds(pad,top,left-2*pad,D(24));
                    field.SetBounds(pad,top+D(28),left-2*pad,D(34));
                }
                Field(bitrateBox,D(192),left-D(142),left-pad,110);
                bitrateSlider.SetBounds(pad,D(230),left-2*pad,D(26));
                Field(threadsBox,D(266),left-D(142),left-pad,110);
                Field(gpuOutputBox,D(320),left-D(142),left-pad,110);
                break;
            case Page.Input:
                Switches(input,78,keyboard);
                Switches(audio,78);
                Field(audioVolume,D(128),right-D(142),right-pad,110);
                volumeSlider.SetBounds(pad,D(166),right-2*pad,D(26));
                Field(audioDelay,D(204),right-D(142),right-pad,110);
                delaySlider.SetBounds(pad,D(242),right-2*pad,D(26));
                audioHint.SetBounds(pad,D(274),right-2*pad,D(90));
                break;
            case Page.Startup:
                connection.SetBounds(x,second.Bottom+pad,right,connectionHeight);
                Switches(startup,89,startInTrayCheck);
                Switches(tabletPower,compactRow,knownTablet);
                Switches(connection,compactRow);
                break;
        }
        return page == Page.Startup ? connection.Bottom : second.Bottom;
    }
}
