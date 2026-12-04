using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using CoWorkly.Models;
using ShapePath = System.Windows.Shapes.Path;

namespace CoWorkly;

// The elevation and its interactive regions use the same projected storey outlines.
internal sealed class BuildingElevation(Floor[] floors)
{
    private const double Length = 218, Depth = 114, Storey = 39;
    public double Width => 590;
    public double Height => 232 + Storey * floors.Length;
    private double Roof => Storey * floors.Length;
    private readonly Dictionary<string, SolidColorBrush> brushes = new();
    private DrawingContext pen = null!;

    private SolidColorBrush Brush(string hex)
    {
        if (brushes.TryGetValue(hex, out var existing)) return existing;
        var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
        brush.Freeze();
        return brushes[hex] = brush;
    }

    private Point P(double x, double y, double z) => new(211 + (x-y)*1.24, 28 + Roof + (x+y)*.48 - z);

    private static StreamGeometry Polygon(params Point[] points)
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

    private void Face(string tone, params Point[] points) => pen.DrawGeometry(Brush(tone), null, Polygon(points));

    private void Block(double x,double y,double w,double d,double z,double h,string top,string front,string side)
    {
        Face(front,P(x,y+d,z),P(x+w,y+d,z),P(x+w,y+d,z+h),P(x,y+d,z+h));
        Face(side,P(x+w,y,z),P(x+w,y+d,z),P(x+w,y+d,z+h),P(x+w,y,z+h));
        Face(top,P(x,y,z+h),P(x+w,y,z+h),P(x+w,y+d,z+h),P(x,y+d,z+h));
    }

    private StreamGeometry Band(double bottom) => Polygon(P(0,Depth,bottom),P(Length,Depth,bottom),
        P(Length,0,bottom),P(Length,0,bottom+Storey),P(Length,Depth,bottom+Storey),P(0,Depth,bottom+Storey));

    private void FrontGlass(double x,double y,double z,double w,double h)
    {
        Face("#47645F",P(x,y,z),P(x+w,y,z),P(x+w,y,z+h),P(x,y,z+h));
        Face("#B6D2CE",P(x+1.5,y,z+2),P(x+w-1.5,y,z+2),P(x+w-1.5,y,z+h-2),P(x+1.5,y,z+h-2));
        Face("#91B5B2",P(x+1.5,y,z+2),P(x+w-1.5,y,z+2),P(x+w-1.5,y,z+h-2));
        Block(x+w/2,y,1,1,z, h,"#759189","#5D7973","#516B65");
    }

    private void Tree(double x,double y)
    {
        Block(x-2,y-2,4,4,0,15,"#8C7860","#907D64","#6F6757");
        pen.DrawEllipse(Brush("#648771"),null,P(x,y,21),13,18);
        pen.DrawEllipse(Brush("#86A083"),null,P(x-3,y+1,23),9,14);
    }

    private void Architecture()
    {
        Block(-17,-14,Length+40,Depth+48,-7,4,"#D4CFC0","#B5B4A6","#A1A599");
        Block(-12,-10,Length+29,Depth+36,-3,3,"#E4DFCE","#CABFA9","#BCB6A1");
        Tree(-7,Depth+13);
        for(int i=0;i<floors.Length;i++)
        {
            double z=i*Storey;
            Block(0,0,Length,Depth,z,Storey,"#E0DBCA","#DFD8C6","#B3BDAE");
            for(int bay=0;bay<8;bay++)
            {
                double x=7+bay*26;
                if(i==0 && bay is 3 or 4) continue;
                FrontGlass(x,Depth+.2,z+8,21,24);
                Block(x-1,Depth,23,2,z+6,2,"#EDE8D6","#C6BDA8","#B6AC95");
            }
            for(int bay=0;bay<4;bay++)
            {
                double y=5+bay*28;
                Face("#557571",P(Length,y,z+7),P(Length,y+22,z+7),P(Length,y+22,z+32),P(Length,y,z+32));
                Face("#93B2A9",P(Length,y+2,z+9),P(Length,y+20,z+9),P(Length,y+20,z+30),P(Length,y+2,z+30));
                Face("#627F75",P(Length,y+11,z+8),P(Length,y+12,z+8),P(Length,y+12,z+31),P(Length,y+11,z+31));
            }
            Block(-1,-1,Length+2,Depth+2,z+Storey-3,3,"#F3EFDF","#EEE5CE","#C7C9B6");
        }
        Block(-3,-3,Length+6,Depth+6,Roof,3,"#F4F0E2","#CBBEA5","#A6B0A0");
        Block(4,4,Length-8,Depth-8,Roof+3,1,"#C5CCBD","#B0B7A7","#A0AD9E");
        for(int i=0;i<5;i++)
            Block(26+i*19,28,17,40,Roof+4,4,"#91AFAB","#C5C6B5","#708F89");
        for(int i=0;i<3;i++)
        {
            Block(145,17+i*29,49,15,Roof+4,4,"#A58968","#9D8160","#837559");
            Block(147,19+i*29,45,11,Roof+8,4,"#8FA282","#758D70","#687C60");
        }
        for(int i=0;i<3;i++)
            Block(80,Depth+2,56,22-i*6,0+i*2,2,"#D6CDB8","#B8AE98","#A79F8D");
        FrontGlass(84,Depth+.5,4,47,26);
        Block(78,Depth,59,12,29,3,"#92A69A","#587A69","#4A685C");
        Tree(Length+9,Depth+10);
    }

    public void Draw(Canvas canvas,Action<Floor> open,Action<Floor?> preview)
    {
        var drawing = new DrawingGroup();
        using(pen=drawing.Open()) Architecture();
        drawing.Freeze();
        var bounds=drawing.Bounds;
        var image=new Image { Source=new DrawingImage(drawing), Width=bounds.Width, Height=bounds.Height, IsHitTestVisible=false };
        Canvas.SetLeft(image,bounds.Left);Canvas.SetTop(image,bounds.Top);canvas.Children.Add(image);
        var entrance=P(107,Depth+26,0);
        var entry=new TextBlock {Text="↑  Главный вход", Foreground=Brush("#355749"),FontWeight=FontWeights.SemiBold};
        Canvas.SetLeft(entry,entrance.X-41);Canvas.SetTop(entry,entrance.Y+5);canvas.Children.Add(entry);

        for(int i=0;i<floors.Length;i++)
        {
            var floor=floors[i];
            var title=$"Этаж {floor.Number}. {floor.Description}";
            var band=new ShapePath { Data=Band(i*Storey), Fill=Brushes.Transparent, StrokeThickness=1.5, Cursor=Cursors.Hand, ToolTip=title };
            canvas.Children.Add(band);
            var point=P(Length,0,(i+.5)*Storey);
            var line=new System.Windows.Shapes.Line {X1=point.X,Y1=point.Y,X2=point.X+25,Y2=point.Y,
                Stroke=Brush("#829A89"), IsHitTestVisible=false };
            canvas.Children.Add(line);
            var badge=new Button { Content=$"Этаж {floor.Number}", ToolTip=title, Padding=new Thickness(9,3,9,3),
                Style=(Style)canvas.FindResource("MapButton"),Background=Brush("#E7EDE3"),BorderBrush=Brush("#BCCABA"),
                Foreground=Brush("#204536"), FontWeight=FontWeights.SemiBold };
            AutomationProperties.SetName(badge,title);
            Canvas.SetLeft(badge,point.X+25);Canvas.SetTop(badge,point.Y-14);canvas.Children.Add(badge);
            void Update()
            {
                bool active=band.IsMouseOver || badge.IsMouseOver || badge.IsKeyboardFocused;
                band.Fill=active?Brush("#7059AB80"):Brushes.Transparent;
                band.Stroke=active?Brush("#2E7052"):null;
                badge.Background=active?Brush("#C5E5CC"):Brush("#E7EDE3");
                preview(active?floor:null);
            }
            band.MouseEnter+=(_,_)=>Update();band.MouseLeave+=(_,_)=>Update();
            badge.MouseEnter+=(_,_)=>Update();badge.MouseLeave+=(_,_)=>Update();
            badge.GotKeyboardFocus+=(_,_)=>Update();badge.LostKeyboardFocus+=(_,_)=>Update();
            band.MouseLeftButtonUp+=(_,e)=>{e.Handled=true;open(floor);};
            badge.Click+=(_,_)=>open(floor);
        }
    }
}
