namespace CoWorkly.Data;

internal sealed record DirectoryRoom(int Number, string Name, string Type, int Rows, int Columns, string Prefix, string? PreviousName = null);

internal static class BuildingDirectory
{
    internal static readonly DirectoryRoom[] Rooms =
    [
        new(101,"Open Space А","open_space",3,4,"A"), new(102,"Переговорная «Токио»","meeting_room",2,3,"T"),
        new(103,"Phone Booth","phone_booth",1,2,"PB"), new(104,"Кофейня","kitchen",2,3,"C"),
        new(105,"Гостиная","lounge",2,3,"L"), new(106,"Бюро приёма гостей","reception",2,2,"M","Кабинет встреч"),
        new(201,"Open Space Б","open_space",4,4,"B"), new(202,"Переговорная «Париж»","meeting_room",2,2,"P"),
        new(203,"Тихий кабинет","focus",1,3,"F"), new(204,"Командная зона","open_space",3,3,"D"),
        new(205,"Лаборатория устройств","electronics",1,2,"V","Видеосвязь"), new(206,"Читальный зал","library",2,4,"R"),
        new(301,"VIP-зона","open_space",2,4,"V"), new(302,"Кухня-лаунж","kitchen",2,5,"K"),
        new(303,"Зал совета","meeting_room",2,4,"S"), new(304,"Бизнес-гостиная","lounge",2,3,"L"),
        new(305,"Личный кабинет","focus",1,2,"F"), new(306,"Зал презентаций","presentation",2,3,"O","Переговорная «Осло»"),
        new(401,"Дизайн-студия","studio",2,4,"D"), new(402,"Макетная","workshop",2,3,"W"),
        new(403,"Подкастная","recording",1,3,"P"), new(404,"Монтажная","studio",2,2,"M"),
        new(405,"Фотопавильон","photo",2,3,"A","Фотоателье"), new(406,"Проектная мастерская","workshop",2,4,"W"),
        new(501,"Лекторий","classroom",4,4,"L"), new(502,"Языковой класс","language",3,4,"C","Класс практики"),
        new(503,"Зал семинаров","meeting_room",3,3,"S"), new(504,"Учебная студия","studio",2,4,"U"),
        new(505,"Тьюторская","focus",1,3,"T"), new(506,"Клуб дискуссий","lounge",2,4,"K"),
        new(601,"Библиотека","library",3,4,"B"), new(602,"Зимний сад","garden",2,4,"G"),
        new(603,"Чайная","kitchen",2,3,"T"), new(604,"Зона отдыха","lounge",2,4,"L"),
        new(605,"Зал винила","listening",2,3,"M","Медиатека"), new(606,"Кабинет чтения","focus",1,3,"R")
    ];
}
