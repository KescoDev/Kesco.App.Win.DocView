using System.Data;

namespace Kesco.App.Win.DocView.Common
{
    /// <summary>
    /// Персона
    /// </summary>
    public class Person
    {
        public Person(DataRow dr)
        {
            ID = dr.IsNull(AppEnvironment.PersonData.IDField) ? 0 : (int)dr[AppEnvironment.PersonData.IDField];
            Name = ID == 0
                       ? AppEnvironment.StringResources.GetString("Blocks.Person.All")
                       : (dr.IsNull(AppEnvironment.PersonData.NameField)
                              ? AppEnvironment.StringResources.GetString("Blocks.Person.Message1")
                              : dr[AppEnvironment.PersonData.NameField].ToString());
        }

        public int ID { get; private set; }

        public string Name { get; private set; }

        public override string ToString()
        {
            return Name;
        }
    }
}
