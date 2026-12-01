using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using CoWorkly.Models;

namespace CoWorkly;

// A room's floor, furniture and mouse target share the same coordinates.
internal sealed class FloorCutaway(Room[] rooms, int floorNumber)
{
    private const double Bay = 108, Depth = 84, Passage = 26;
    // The street-facing wing and courtyard wing have different proportions on each storey.
    private (int StreetRooms, double StreetDepth) Profile => floorNumber switch
    {
        2 => (4, 94), 3 => (2, 101), 4 => (3, 104),
        5 => (2, 116), 6 => (4, 80), _ => (3, 84)
    };
    private double TotalDepth => 188;
    private double Length => Math.Max(290, Math.Ceiling(rooms.Length / 2.0) * Bay);
    private sealed record Footprint(Room Room, double X, double Y, double Width, double Depth, bool Rear);
    private IEnumerable<Footprint> Layout()
    {
        var rearCount = rooms.Length == 1 ? 1 : Math.Clamp(Profile.StreetRooms, 1, rooms.Length - 1);
        for (int wing = 0; wing < 2; wing++)
        {
            var members = wing == 0 ? rooms.Take(rearCount).ToArray() : rooms.Skip(rearCount).ToArray();
            var total = members.Sum(room => Math.Sqrt(Math.Max(1, room.Capacity)));
            double x = 0;
            foreach (var room in members)
            {
                double width = Length * Math.Sqrt(Math.Max(1, room.Capacity)) / total;
                yield return new(room, x, wing == 0 ? 0 : Profile.StreetDepth + Passage, width,
                    wing == 0 ? Profile.StreetDepth : TotalDepth - Profile.StreetDepth - Passage, wing == 0);
                x += width;
            }
        }
    }

    public double Width => (Length + TotalDepth) * 1.27 + 48;
    public double Height => (Length + TotalDepth) * 0.65 + 97;
    private DrawingContext pen = null!;
    private readonly Dictionary<string, SolidColorBrush> palette = new();

    private SolidColorBrush Color(string hex)
    {
        if (!palette.TryGetValue(hex, out var brush))
        {
            brush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
            brush.Freeze();
            palette.Add(hex, brush);
        }
        return brush;
    }

    private Footprint? drawingRoom;

    private Point P(double x, double y, double z = 0)
    {
        if (drawingRoom is { } section)
        {
            x = section.X + x * section.Width / Bay;
            y = section.Y + y * section.Depth / Depth;
        }
        return new(24 + (TotalDepth + x - y) * 1.27, 46 + (x + y) * .65 - z);
    }

    private static StreamGeometry Shape(params Point[] points)
    {
        var shape = new StreamGeometry();
        using (var ctx = shape.Open())
        {
            ctx.BeginFigure(points[0], true, true);
            ctx.PolyLineTo(points.Skip(1).ToArray(), true, false);
        }
        shape.Freeze();
        return shape;
    }

    private void Face(string tone, params Point[] points) => pen.DrawGeometry(Color(tone), null, Shape(points));

    private void Top(double x,double y,double w,double d,double z,string tone) =>
        Face(tone,P(x,y,z),P(x+w,y,z),P(x+w,y+d,z),P(x,y+d,z));

    private void Box(double x,double y,double w,double d,double z,double h,string top,string front,string side)
    {
        Face(front,P(x,y+d,z),P(x+w,y+d,z),P(x+w,y+d,z+h),P(x,y+d,z+h));
        Face(side,P(x+w,y,z),P(x+w,y+d,z),P(x+w,y+d,z+h),P(x+w,y,z+h));
        Top(x,y,w,d,z+h,top);
    }

    private void Stroke(Point a, Point b, string tone,double width=1) =>
        pen.DrawLine(new Pen(Color(tone),width),a,b);

    public void Draw(Canvas canvas, Action<Room> open)
    {
        if (rooms.Length == 0) return;
        var layout = Layout().ToArray();
        var drawing = new DrawingGroup();
        using (pen = drawing.Open())
        {
            Top(4,5,Length,TotalDepth,-9,"#C8C8B9");
            Box(0,0,Length,TotalDepth,-7,7,"#DBD5C6","#7A796E","#595F59");
            for(int i=0;i<3;i++)
                Box(Length,Profile.StreetDepth+3+i*1.5,12-i*3,Passage-6-i*3,-7+i*2,2,"#CDC8B7","#A6A08E","#898779");
            Top(0,Profile.StreetDepth,Length,Passage,0,"#E2DBC8");
            foreach (var section in layout)
            {
                // Map the standard furniture drawing to the actual room footprint.
                drawingRoom = section;
                DrawRoom(section.Room,0,0,section.Rear,section.X < .01,section.X + section.Width > Length - .01);
                drawingRoom = null;
            }
        }
        drawing.Freeze();
        var art=new Image { Source=new DrawingImage(drawing), Stretch=Stretch.Fill,
            Width=drawing.Bounds.Width, Height=drawing.Bounds.Height, IsHitTestVisible=false };
        Canvas.SetLeft(art,drawing.Bounds.Left); Canvas.SetTop(art,drawing.Bounds.Top);
        canvas.Children.Add(art);

        foreach(var section in layout)
        {
            var room=section.Room;
            double x=section.X, y=section.Y, w=section.Width, d=section.Depth;
            var hit=new System.Windows.Shapes.Path { Data=Shape(P(x,y),P(x+w,y),P(x+w,y+d),P(x,y+d)),
                Fill=Brushes.Transparent, Cursor=Cursors.Hand, ToolTip=room.Name };
            hit.MouseEnter+=(_,_)=>hit.Fill=Color("#3062B78B");
            hit.MouseLeave+=(_,_)=>hit.Fill=Brushes.Transparent;
            hit.MouseLeftButtonUp+=(_,e)=>{e.Handled=true;open(room);};
            canvas.Children.Add(hit);
            var anchor=P(x+w*.6,y+d*.65,7);
            var number=room.Name.Split(':')[0];
            var badge=new Button { Content=number.Length<=6?number:room.Id.ToString(), ToolTip=room.Name, Cursor=Cursors.Hand,
                Background=Color("#214838"),Foreground=Brushes.White,Style=(Style)canvas.FindResource("MapButton"),
                BorderBrush=Color("#E2E5D9"),Padding=new Thickness(5,1,5,1),FontWeight=FontWeights.Bold,MinWidth=38 };
            AutomationProperties.SetName(badge,room.Name);
            badge.Click+=(_,_)=>open(room);
            Canvas.SetLeft(badge,anchor.X-19);Canvas.SetTop(badge,anchor.Y-10);canvas.Children.Add(badge);
        }
    }

    private void DrawRoom(Room room,double x,double y,bool rear,bool first,bool last)
    {
        bool tile=room.Type is "kitchen" or "workshop" or "studio";
        var floor=room.Type switch { "library" or "lounge"=>"#C3A481","garden"=>"#AFB394",
            "recording" or "phone_booth"=>"#A3B5B5","meeting_room"=>"#D1B68B",_=>tile?"#C9C8BB":"#D7C6A7"};
        Top(x,y,Bay,Depth,0,floor);
        for(int i=1;i<9;i++)
        {
            double px=x+i*12;
            Stroke(P(px,y),P(px,y+Depth),tile?"#B4B5A9":"#BFAD90",.65);
            for(double dy=tile?14:(i%2==0?20:39);dy<Depth;dy+=tile?14:42)
                Stroke(P(px-12,y+dy),P(px,y+dy),"#B9AD98",.65);
        }
        // Tall rear walls and low cut edges keep the contents visible from above.
        if(rear)
        {
            Wall(x,y,Bay,3,28);
            for(int k=0;k<2;k++) Window(x+14+k*47,y+3);
        }
        else
        {
            Wall(x,y,18,3,17);Wall(x+40,y,Bay-40,3,17);
            Top(x+18,y-2,22,6,1,"#AE8C64");
        }
        Wall(x,y,3,Depth,first?24:17);
        Furnish(room.Type,x+6,y+8);
        if(rear) {Wall(x,y+Depth-2,18,2,7);Wall(x+40,y+Depth-2,Bay-40,2,7);}
        else Wall(x,y+Depth-2,Bay,2,7);
        if(last) Wall(x+Bay-2,y,2,Depth,8);
    }

    private void Wall(double x,double y,double w,double d,double h) =>
        Box(x,y,w,d,0,h,"#F7F5E9","#C3C6BB","#A8AFA4");

    private void Window(double x,double y)
    {
        Face("#80999C",P(x,y,9),P(x+32,y,9),P(x+32,y,24),P(x,y,24));
        Face("#BCD4D4",P(x+2,y,11),P(x+30,y,11),P(x+30,y,22),P(x+2,y,22));
        Stroke(P(x+16,y,10),P(x+16,y,23),"#F2F1E5",1.7);
        Box(x-1,y,34,2,8,2,"#EAE6D7","#A5AEA5","#969B90");
    }

    private void Desk(double x,double y,double w,double d)
    {
        Box(x+2,y+2,3,d-3,0,8,"#9D876B","#88745E","#736654");
        Box(x+w-5,y+2,3,d-3,0,8,"#9D876B","#88745E","#736654");
        Box(x,y,w,d,8,2,"#E2C79F","#B79A74","#AA8E68");
    }

    private void Chair(double x,double y)
    {
        Box(x,y,9,9,2,4,"#71958A","#486B60","#37594E");
        Box(x,y+7,9,2,6,5,"#8FA99A","#597C6D","#48675B");
    }

    private void Sofa(double x,double y)
    {
        Box(x,y,33,15,0,6,"#A6BBA6","#718C76","#677E68");
        Box(x,y,33,3,6,8,"#B9C9AC","#8BA385","#748F75");
        Box(x,y+3,3,12,6,4,"#B0C2A8","#879C84","#768C75");
        Box(x+30,y+3,3,12,6,4,"#B0C2A8","#879C84","#768C75");
    }

    private void Plant(double x,double y)
    {
        Box(x,y,9,9,0,9,"#C2926E","#BD8762","#986D51");
        foreach(var (dx,dy,z) in new[]{(-2,0,13),(4,-2,18),(7,4,14),(1,6,16)})
            pen.DrawEllipse(Color(z%2==0?"#789266":"#537B60"),null,P(x+dx+3,y+dy+3,z),6,9);
    }

    private void Furnish(string type,double x,double y)
    {
        switch(type)
        {
            case "reception":
                Sofa(x+4,y+12); Desk(x+50,y+22,32,14);
                Box(x+46,y+23,4,26,0,13,"#D6B38F","#B08B6F","#98765B");
                Chair(x+59,y+39); break;
            case "electronics":
                Desk(x+8,y+7,68,16); Chair(x+18,y+28); Chair(x+52,y+28);
                for(int i=0;i<3;i++) Box(x+12+i*20,y+10,13,7,10,7,"#8EA8A0","#496666","#385352");
                break;
            case "presentation":
                Box(x+14,y+3,64,3,2,23,"#D9DBCD","#E9EDE3","#88948A");
                for(int j=0;j<2;j++) for(int i=0;i<4;i++) Chair(x+16+i*17,y+20+j*16);
                break;
            case "photo":
                Box(x+12,y+4,57,3,0,22,"#F5F1E5","#EBE7DA","#A19D91");
                Top(x+12,y+7,57,29,.1,"#EBE7DA");
                for(int i=0;i<2;i++) {
                    double px=x+8+i*65;
                    Box(px,y+28,7,7,0,2,"#56605E","#37403D","#313B38");
                    Box(px+3,y+31,1,1,2,17,"#66706A","#454E47","#454E47");
                    Box(px,y+29,9,4,19,7,"#B9BEB4","#F7F1DC","#424D46");
                }
                break;
            case "language":
                for(int i=0;i<4;i++){
                    Desk(x+4+i*21,y+12,20,16); Chair(x+8+i*21,y+31);
                    Box(x+4+i*21,y+12,2,16,10,8,"#B1BEC0","#95A8A9","#7C9999");
                }
                break;
            case "listening":
                Sofa(x+18,y+32); Desk(x+20,y+6,44,12);
                Top(x+28,y+7,19,10,10.2,"#454B45");
                pen.DrawEllipse(Color("#242C28"),null,P(x+37,y+12,11),5,3);
                for(int i=0;i<2;i++) Box(x+7+i*64,y+8,10,10,0,17,"#86755E","#695C4E","#48483F");
                break;
            case "meeting_room":
                Top(x+13,y+8,69,44,0,"#9DAD9C");
                Desk(x+22,y+21,51,17);
                for(int i=0;i<3;i++){Chair(x+23+i*18,y+9);Chair(x+23+i*18,y+40);}
                break;
            case "lounge": case "garden":
                Top(x+12,y+10,73,43,0,"#CCB79B"); Sofa(x+12,y+10); Sofa(x+52,y+13);
                Desk(x+34,y+33,26,13); if(type=="garden"){Plant(x+8,y+39);Plant(x+73,y+42);}
                break;
            case "kitchen":
                Box(x+4,y,77,13,0,14,"#E5E3D8","#AD9576","#8F806B");
                Top(x+12,y+2,16,8,14.2,"#889A99"); Top(x+48,y+2,19,9,14.2,"#414D48");
                Desk(x+19,y+30,39,12); Chair(x+22,y+46);Chair(x+44,y+46);break;
            case "library":
                for(int i=0;i<2;i++){
                    Box(x+i*39,y,35,8,0,18,"#D8BA8C","#A98A64","#8A7156");
                    for(int j=0;j<7;j++) Box(x+i*39+2+j*4,y+8,2.7,1,5,9,"#BBC4AE",j%2==0?"#657F74":"#C89575","#847760");
                }
                Desk(x+19,y+32,49,12);Chair(x+26,y+46);Chair(x+50,y+46);break;
            case "classroom":
                for(int j=0;j<2;j++) for(int i=0;i<3;i++){Desk(x+i*30,y+j*27,21,10);Chair(x+6+i*30,y+12+j*27);}
                break;
            case "phone_booth": case "focus": case "recording":
                Desk(x+8,y+5,37,15); Chair(x+20,y+23); Sofa(x+52,y+32);
                if(type=="recording") Box(x+12,y+7,18,3,10,9,"#53665D","#334842","#40524C");break;
            case "workshop": case "studio":
                Desk(x+13,y+14,58,25);Chair(x+19,y+43);Chair(x+51,y+43);
                Box(x+18,y+17,18,10,10,3,"#90A19A","#778D80","#546E63");break;
            default:
                for(int j=0;j<2;j++) for(int i=0;i<2;i++){
                    double a=x+8+i*41,b=y+j*32;
                    Desk(a,b,30,13);Box(a+5,b+2,16,2,10,7,"#54665F","#354C45","#41564F");Chair(a+10,b+15);
                }
                break;
        }
        Plant(x+84,y+6);
    }
}
