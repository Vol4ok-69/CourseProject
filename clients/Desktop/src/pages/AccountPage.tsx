import {
  AlertCircle,
  Copy,
  ExternalLink,
  Github,
  KeyRound,
  Loader2,
  RefreshCw,
  Send,
  Trash2,
  X
} from "lucide-react";
import { useCallback, useEffect, useState, type FormEvent } from "react";
import { changePassword, changeUsername } from "../api/authApi";
import { formatApiError } from "../api/errors";
import {
  createBotLinkToken,
  getBotStatus,
  getGitHubStatus,
  removeGitHubToken,
  setGitHubToken,
  unlinkBotAccount,
  updateBotNotifications
} from "../api/integrationsApi";
import { openExternalUrl } from "../api/runtime";
import { Avatar } from "../components/Avatar";
import { PageHeader } from "../components/PageHeader";
import { useAuth } from "../state/AuthContext";
import type {
  BotAccountStatusDto,
  BotLinkTokenResponseDto,
  GitHubIntegrationStatusDto
} from "../types/api";
import { formatDateTime } from "../utils/format";

interface AccountPageProps {
  onToast: (message: string) => void;
}

export function AccountPage({ onToast }: AccountPageProps) {
  const { user, updateAccessToken, refreshUser } = useAuth();

  // Profile username form
  const [usernameInput, setUsernameInput] = useState(user?.username ?? "");
  const [savingUsername, setSavingUsername] = useState(false);
  const [usernameError, setUsernameError] = useState<string | null>(null);

  // Password form
  const [currentPassword, setCurrentPassword] = useState("");
  const [newPassword, setNewPassword] = useState("");
  const [confirmPassword, setConfirmPassword] = useState("");
  const [savingPassword, setSavingPassword] = useState(false);
  const [passwordError, setPasswordError] = useState<string | null>(null);

  // GitHub integration
  const [githubStatus, setGithubStatus] = useState<GitHubIntegrationStatusDto | null>(null);
  const [loadingGithub, setLoadingGithub] = useState(true);
  const [githubError, setGithubError] = useState<string | null>(null);
  const [githubTokenInput, setGithubTokenInput] = useState("");
  const [savingGithub, setSavingGithub] = useState(false);
  const [confirmRemoveGithub, setConfirmRemoveGithub] = useState(false);

  // Telegram Bot integration
  const [botStatus, setBotStatus] = useState<BotAccountStatusDto | null>(null);
  const [loadingBot, setLoadingBot] = useState(true);
  const [botError, setBotError] = useState<string | null>(null);
  const [togglingBotNotifications, setTogglingBotNotifications] = useState(false);
  const [creatingLinkToken, setCreatingLinkToken] = useState(false);
  const [linkTokenInfo, setLinkTokenInfo] = useState<BotLinkTokenResponseDto | null>(null);
  const [confirmUnlinkBot, setConfirmUnlinkBot] = useState(false);
  const [unlinkingBot, setUnlinkingBot] = useState(false);

  useEffect(() => {
    if (user?.username) {
      setUsernameInput(user.username);
    }
  }, [user?.username]);

  const loadGithub = useCallback(async () => {
    setLoadingGithub(true);
    setGithubError(null);
    try {
      const status = await getGitHubStatus();
      setGithubStatus(status);
    } catch (err) {
      setGithubError(formatApiError(err));
    } finally {
      setLoadingGithub(false);
    }
  }, []);

  const loadBot = useCallback(async () => {
    setLoadingBot(true);
    setBotError(null);
    try {
      const status = await getBotStatus();
      setBotStatus(status);
    } catch (err) {
      setBotError(formatApiError(err));
    } finally {
      setLoadingBot(false);
    }
  }, []);

  useEffect(() => {
    void loadGithub();
    void loadBot();
  }, [loadGithub, loadBot]);

  if (!user) {
    return null;
  }

  const initials = user.username.slice(0, 2).toUpperCase();

  const copyToClipboard = async (value: string, label: string) => {
    try {
      if (navigator.clipboard?.writeText) {
        await navigator.clipboard.writeText(value);
        onToast(`${label} скопирован.`);
      } else {
        onToast("Буфер обмена недоступен в текущей среде.");
      }
    } catch {
      onToast(`Не удалось скопировать ${label.toLowerCase()}.`);
    }
  };

  const handleUsernameSubmit = async (e: FormEvent) => {
    e.preventDefault();
    setUsernameError(null);

    const trimmed = usernameInput.trim();
    if (trimmed.length < 3 || trimmed.length > 50) {
      setUsernameError("Имя пользователя должно содержать от 3 до 50 символов.");
      return;
    }

    setSavingUsername(true);
    try {
      const res = await changeUsername({ username: trimmed });
      updateAccessToken(res.accessToken);
      onToast("Имя пользователя обновлено.");
      await refreshUser();
    } catch (err) {
      setUsernameError(formatApiError(err));
    } finally {
      setSavingUsername(false);
    }
  };

  const handlePasswordSubmit = async (e: FormEvent) => {
    e.preventDefault();
    setPasswordError(null);

    if (!currentPassword) {
      setPasswordError("Введите текущий пароль.");
      return;
    }
    if (newPassword.length < 6) {
      setPasswordError("Новый пароль должен содержать не менее 6 символов.");
      return;
    }
    if (newPassword !== confirmPassword) {
      setPasswordError("Новый пароль и подтверждение не совпадают.");
      return;
    }

    setSavingPassword(true);
    try {
      const res = await changePassword({
        currentPassword,
        newPassword
      });
      setCurrentPassword("");
      setNewPassword("");
      setConfirmPassword("");
      updateAccessToken(res.accessToken);
      onToast("Пароль успешно изменён.");
      await refreshUser();
    } catch (err) {
      setPasswordError(formatApiError(err));
    } finally {
      setSavingPassword(false);
    }
  };

  const handleSaveGithubToken = async (e: FormEvent) => {
    e.preventDefault();
    setGithubError(null);

    const trimmed = githubTokenInput.trim();
    if (!trimmed) {
      setGithubError("Введите GitHub Personal Access Token.");
      return;
    }

    setSavingGithub(true);
    try {
      const status = await setGitHubToken({ token: trimmed });
      setGithubStatus(status);
      setGithubTokenInput("");
      onToast("Токен GitHub сохранён.");
      await refreshUser();
    } catch (err) {
      setGithubError(formatApiError(err));
    } finally {
      setSavingGithub(false);
    }
  };

  const handleRemoveGithub = async () => {
    setSavingGithub(true);
    setGithubError(null);
    try {
      const status = await removeGitHubToken();
      setGithubStatus(status);
      setConfirmRemoveGithub(false);
      onToast("Интеграция с GitHub отключена.");
      await refreshUser();
    } catch (err) {
      setGithubError(formatApiError(err));
    } finally {
      setSavingGithub(false);
    }
  };

  const handleToggleBotNotifications = async () => {
    if (!botStatus || !botStatus.isLinked || togglingBotNotifications) {
      return;
    }

    const previous = botStatus.isNotificationsEnabled;
    const next = !previous;

    setTogglingBotNotifications(true);
    setBotError(null);
    setBotStatus({ ...botStatus, isNotificationsEnabled: next });

    try {
      const updated = await updateBotNotifications({ isEnabled: next });
      setBotStatus(updated);
      onToast(
        updated.isNotificationsEnabled
          ? "Уведомления Telegram-бота включены."
          : "Уведомления Telegram-бота отключены."
      );
    } catch (err) {
      setBotStatus({ ...botStatus, isNotificationsEnabled: previous });
      const msg = formatApiError(err);
      setBotError(msg);
      onToast(msg);
    } finally {
      setTogglingBotNotifications(false);
    }
  };

  const handleCreateBotLinkToken = async () => {
    setCreatingLinkToken(true);
    setBotError(null);
    try {
      const tokenDto = await createBotLinkToken();
      setLinkTokenInfo(tokenDto);
      onToast("Одноразовый токен привязки создан.");
    } catch (err) {
      setBotError(formatApiError(err));
    } finally {
      setCreatingLinkToken(false);
    }
  };

  const handleUnlinkBot = async () => {
    setUnlinkingBot(true);
    setBotError(null);
    try {
      await unlinkBotAccount();
      setConfirmUnlinkBot(false);
      setLinkTokenInfo(null);
      await loadBot();
      onToast("Telegram-бот отвязан от аккаунта.");
    } catch (err) {
      setBotError(formatApiError(err));
    } finally {
      setUnlinkingBot(false);
    }
  };

  return (
    <>
      <PageHeader
        title="Аккаунт"
        description="Управление профилем, паролем, интеграцией GitHub и привязкой Telegram-бота."
      />

      <div className="account-grid">
        <section className="standard-panel account-card">
          <div className="account-user">
            <Avatar initials={initials} />
            <div>
              <h2>{user.username}</h2>
              <p>
                Роль: <b>{user.roleName}</b> · Проектов: <b>{user.projectsCount}</b>
              </p>
            </div>
            <span className="visibility">#{user.id}</span>
          </div>

          <form onSubmit={(e) => void handleUsernameSubmit(e)} className="account-fields">
            <h3 className="account-section-title">Смена имени пользователя</h3>
            {usernameError && (
              <div className="alert-error" role="alert">
                <AlertCircle size={16} />
                <span>{usernameError}</span>
              </div>
            )}
            <label>
              Имя пользователя (3–50 символов)
              <input
                className="field"
                value={usernameInput}
                onChange={(e) => setUsernameInput(e.target.value)}
                disabled={savingUsername}
                autoComplete="username"
              />
            </label>
            <button type="submit" className="gh-button primary" disabled={savingUsername}>
              {savingUsername && <Loader2 size={13} className="spin" />}
              Сохранить имя
            </button>
          </form>

          <form
            onSubmit={(e) => void handlePasswordSubmit(e)}
            className="account-fields account-section-divider"
          >
            <h3 className="account-section-title">
              <KeyRound size={14} /> Смена пароля
            </h3>
            {passwordError && (
              <div className="alert-error" role="alert">
                <AlertCircle size={16} />
                <span>{passwordError}</span>
              </div>
            )}
            <label>
              Текущий пароль
              <input
                className="field"
                type="password"
                value={currentPassword}
                onChange={(e) => setCurrentPassword(e.target.value)}
                disabled={savingPassword}
                autoComplete="current-password"
              />
            </label>
            <label>
              Новый пароль (от 6 символов)
              <input
                className="field"
                type="password"
                value={newPassword}
                onChange={(e) => setNewPassword(e.target.value)}
                disabled={savingPassword}
                autoComplete="new-password"
              />
            </label>
            <label>
              Подтверждение нового пароля
              <input
                className="field"
                type="password"
                value={confirmPassword}
                onChange={(e) => setConfirmPassword(e.target.value)}
                disabled={savingPassword}
                autoComplete="new-password"
              />
            </label>
            <button type="submit" className="gh-button primary" disabled={savingPassword}>
              {savingPassword && <Loader2 size={13} className="spin" />}
              Обновить пароль
            </button>
          </form>
        </section>

        <div className="account-stack">
          <section className="standard-panel account-card">
            <div className="panel-toolbar account-card-head">
              <div>
                <b>Интеграция с GitHub</b>
                <small>Personal Access Token для синхронизации приватных и публичных репозиториев</small>
              </div>
              <button
                type="button"
                className="gh-button compact"
                onClick={() => void loadGithub()}
                disabled={loadingGithub}
              >
                <RefreshCw size={12} className={loadingGithub ? "spin" : ""} /> Обновить
              </button>
            </div>

            {githubError && (
              <div className="alert-error" role="alert" style={{ marginTop: 12 }}>
                <AlertCircle size={16} />
                <span>{githubError}</span>
              </div>
            )}

            <div className="connected-service">
              <div className="github-service">
                <Github size={22} />
              </div>
              <div>
                <b>GitHub</b>
                <small>
                  {loadingGithub && !githubStatus
                    ? "Загрузка статуса…"
                    : githubStatus?.isConnected
                      ? `${githubStatus.gitHubUsername ? `@${githubStatus.gitHubUsername}` : "Подключён"}${
                          githubStatus.connectedAt
                            ? ` · ${formatDateTime(githubStatus.connectedAt)}`
                            : ""
                        }`
                      : "Токен не подключён"}
                </small>
              </div>
              <span
                className={`health-pill ${githubStatus?.isConnected ? "ok" : "neutral"}`}
              >
                {githubStatus?.isConnected ? "Подключён" : "Отключён"}
              </span>
            </div>

            <form onSubmit={(e) => void handleSaveGithubToken(e)} className="account-fields">
              <label>
                Personal Access Token (Read-only)
                <input
                  className="field mono"
                  type="password"
                  value={githubTokenInput}
                  onChange={(e) => setGithubTokenInput(e.target.value)}
                  placeholder="github_pat_..."
                  disabled={savingGithub}
                  autoComplete="off"
                />
              </label>
              <p className="helper" style={{ margin: 0 }}>
                Достаточно токена с правами только на чтение репозиториев (<code>Contents: Read-only</code>).
              </p>
              <div className="inline-actions">
                <button type="submit" className="gh-button primary" disabled={savingGithub}>
                  {savingGithub && <Loader2 size={13} className="spin" />}
                  Сохранить токен
                </button>
                {githubStatus?.isConnected && (
                  <button
                    type="button"
                    className="gh-button danger"
                    disabled={savingGithub}
                    onClick={() => setConfirmRemoveGithub(true)}
                  >
                    <Trash2 size={13} /> Отключить
                  </button>
                )}
              </div>
            </form>
          </section>

          <section className="standard-panel account-card">
            <div className="panel-toolbar account-card-head">
              <div>
                <b>Telegram-бот</b>
                <small>Привязка аккаунта для запуска анализов и получения уведомлений</small>
              </div>
              <button
                type="button"
                className="gh-button compact"
                onClick={() => void loadBot()}
                disabled={loadingBot}
              >
                <RefreshCw size={12} className={loadingBot ? "spin" : ""} /> Обновить
              </button>
            </div>

            {botError && (
              <div className="alert-error" role="alert" style={{ marginTop: 12 }}>
                <AlertCircle size={16} />
                <span>{botError}</span>
              </div>
            )}

            <div className="connected-service">
              <div className="github-service">
                <Send size={20} />
              </div>
              <div>
                <b>Telegram</b>
                <small>
                  {loadingBot && !botStatus
                    ? "Загрузка статуса…"
                    : botStatus?.isLinked
                      ? `${botStatus.botUsername ? `@${botStatus.botUsername}` : "Привязан"}${
                          botStatus.linkedAt ? ` · ${formatDateTime(botStatus.linkedAt)}` : ""
                        }`
                      : "Аккаунт не привязан"}
                </small>
              </div>
              <span className={`health-pill ${botStatus?.isLinked ? "ok" : "neutral"}`}>
                {botStatus?.isLinked ? "Привязан" : "Не привязан"}
              </span>
            </div>

            {botStatus?.isLinked && (
              <div className="bot-notifications-row">
                <div>
                  <b>Уведомления о завершении анализов</b>
                  <small>Отправлять сообщения в Telegram при переходе анализа в Completed / Failed</small>
                </div>
                <button
                  type="button"
                  className={`switch ${botStatus.isNotificationsEnabled ? "on" : ""}`}
                  disabled={togglingBotNotifications}
                  onClick={() => void handleToggleBotNotifications()}
                  aria-label="Переключить уведомления Telegram-бота"
                  aria-pressed={botStatus.isNotificationsEnabled}
                >
                  <i />
                </button>
              </div>
            )}

            <div className="inline-actions" style={{ marginTop: 12 }}>
              <button
                type="button"
                className="gh-button primary"
                disabled={creatingLinkToken}
                onClick={() => void handleCreateBotLinkToken()}
              >
                {creatingLinkToken && <Loader2 size={13} className="spin" />}
                Создать токен привязки
              </button>
              {botStatus?.isLinked && (
                <button
                  type="button"
                  className="gh-button danger"
                  disabled={unlinkingBot}
                  onClick={() => setConfirmUnlinkBot(true)}
                >
                  <Trash2 size={13} /> Отвязать
                </button>
              )}
            </div>

            {linkTokenInfo && (
              <div className="link-token-box">
                <div className="link-token-head">
                  <b>Одноразовый токен привязки</b>
                  <small>Действителен до {formatDateTime(linkTokenInfo.expiresAt)}</small>
                </div>
                <code className="link-token-value mono">{linkTokenInfo.token}</code>
                <div className="inline-actions">
                  <button
                    type="button"
                    className="gh-button compact"
                    onClick={() => void copyToClipboard(linkTokenInfo.token, "Токен")}
                  >
                    <Copy size={12} /> Копировать токен
                  </button>
                  {linkTokenInfo.deepLink && (
                    <>
                      <button
                        type="button"
                        className="gh-button compact"
                        onClick={() =>
                          void copyToClipboard(linkTokenInfo.deepLink as string, "Ссылка")
                        }
                      >
                        <Copy size={12} /> Копировать ссылку
                      </button>
                      <button
                        type="button"
                        className="gh-button compact primary"
                        onClick={() => void openExternalUrl(linkTokenInfo.deepLink as string)}
                      >
                        <ExternalLink size={12} /> Открыть в Telegram
                      </button>
                    </>
                  )}
                </div>
              </div>
            )}
          </section>
        </div>
      </div>

      {confirmRemoveGithub && (
        <div
          className="modal-backdrop"
          onMouseDown={() => !savingGithub && setConfirmRemoveGithub(false)}
        >
          <div className="modal" onMouseDown={(e) => e.stopPropagation()}>
            <div className="modal-head">
              <div>
                <span className="eyebrow">GITHUB</span>
                <h2>Отключить GitHub?</h2>
              </div>
              <button
                type="button"
                className="header-icon"
                disabled={savingGithub}
                onClick={() => setConfirmRemoveGithub(false)}
                aria-label="Закрыть"
              >
                <X size={18} />
              </button>
            </div>
            <p className="helper" style={{ fontSize: 12 }}>
              Сохранённый Personal Access Token будет удалён с сервера. Синхронизация приватных
              репозиториев станет недоступна.
            </p>
            <div className="modal-actions">
              <button
                type="button"
                className="gh-button"
                disabled={savingGithub}
                onClick={() => setConfirmRemoveGithub(false)}
              >
                Отмена
              </button>
              <button
                type="button"
                className="gh-button danger-solid"
                disabled={savingGithub}
                onClick={() => void handleRemoveGithub()}
              >
                {savingGithub && <Loader2 size={13} className="spin" />}
                Отключить
              </button>
            </div>
          </div>
        </div>
      )}

      {confirmUnlinkBot && (
        <div
          className="modal-backdrop"
          onMouseDown={() => !unlinkingBot && setConfirmUnlinkBot(false)}
        >
          <div className="modal" onMouseDown={(e) => e.stopPropagation()}>
            <div className="modal-head">
              <div>
                <span className="eyebrow">TELEGRAM-БОТ</span>
                <h2>Отвязать Telegram-бота?</h2>
              </div>
              <button
                type="button"
                className="header-icon"
                disabled={unlinkingBot}
                onClick={() => setConfirmUnlinkBot(false)}
                aria-label="Закрыть"
              >
                <X size={18} />
              </button>
            </div>
            <p className="helper" style={{ fontSize: 12 }}>
              Привязка Telegram-бота будет удалена, а ожидающие уведомления отменены. При
              необходимости вы сможете привязать бота заново.
            </p>
            <div className="modal-actions">
              <button
                type="button"
                className="gh-button"
                disabled={unlinkingBot}
                onClick={() => setConfirmUnlinkBot(false)}
              >
                Отмена
              </button>
              <button
                type="button"
                className="gh-button danger-solid"
                disabled={unlinkingBot}
                onClick={() => void handleUnlinkBot()}
              >
                {unlinkingBot && <Loader2 size={13} className="spin" />}
                Отвязать
              </button>
            </div>
          </div>
        </div>
      )}
    </>
  );
}
