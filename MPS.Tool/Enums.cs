namespace MPS.Tool
{
    public enum ParameterDataType
    {
        NUMBER,
        TEXT,
        FORMULA,
        BOOLEAN
    }

    public enum DataType
    {
        NONE,
        BIT,
        BYTE,
        INT,
        UINT,
        DINT,
        UDINT,
        REAL,
        LREAL,
        STRING,
        DTL,
        CHARARRAY
    }

    public enum RoleLevel
    {
        PRDOP = 1,
        PRDTL = 2,
        PE = 3,
        ME = 4,
        Admin = 5
    }

    public enum Operation
    {
        Login,
        OutLogin,
        CloseApp,
        Add,
        Update,
        Delete,
        Select
    }

    public enum Device
    {
        Client,
        Phone,
        Tablet
    }
}
