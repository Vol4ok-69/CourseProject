import { PageHeader } from "../components/PageHeader";

export function UsersPage() {
  return (
    <>
      <PageHeader title="Пользователи" description="Управление учётными записями и ролями." />
      <div className="standard-panel">
        <div className="empty-state">
          Администрирование пользователей (<code>/api/admin/users</code>) будет подключено на Этапе 6.
        </div>
      </div>
    </>
  );
}
