import { useEffect, useRef, useState } from 'react';
import { Keyboard, Text, View } from 'react-native';
import { Banner } from '../ui/Banner';
import { Button } from '../ui/Button';
import { TextField } from '../ui/TextField';
import type { IAuthenticationService } from '../../services/Authentication/IAuthenticationService';
import type { AuthenticationResult } from '../../contracts/session';

const retryable = ['network', 'server', 'invalidResponse'];

/** "Olvidé mi contraseña" mode of the ingreso tab. It only requests the link; the password is changed on the Web. */
export function PasswordRecovery({ service, initialCorreo = '', onCancel }: {
  service: IAuthenticationService;
  initialCorreo?: string;
  onCancel: () => void;
}) {
  const [correo, setCorreo] = useState(initialCorreo);
  const [busy, setBusy] = useState(false);
  const [result, setResult] = useState<AuthenticationResult | null>(null);
  const mounted = useRef(false);
  const submitting = useRef(false);

  useEffect(() => {
    mounted.current = true;
    return () => {
      mounted.current = false;
    };
  }, []);

  async function submit() {
    if (submitting.current) return;
    submitting.current = true;
    setBusy(true);
    setResult(null);
    Keyboard.dismiss();
    try {
      const next = await service.requestRecovery({ correo });
      if (mounted.current) setResult(next);
    } finally {
      submitting.current = false;
      if (mounted.current) setBusy(false);
    }
  }

  function renderResult() {
    if (result === null || result.outcome === 'validation') return null;
    if (result.outcome === 'success') return <Banner kind="success">{`${result.message} El enlace se abre en el navegador.`}</Banner>;
    const canRetry = retryable.includes(result.outcome);
    return (
      <Banner
        kind={result.outcome === 'configuration' || result.outcome === 'denied' || result.outcome === 'busy' ? 'warning' : 'error'}
        actionLabel={canRetry ? 'Reintentar' : undefined}
        onAction={canRetry ? () => { void submit(); } : undefined}
      >{result.message}</Banner>
    );
  }

  return (
    <View className="gap-2">
      <View className="gap-1">
        <Text className="text-3xl font-bold text-ink-900" accessibilityRole="header">Recuperar contraseña</Text>
        <Text className="text-base text-ink-500">Escribí tu correo para pedir un enlace y cambiar la contraseña desde el navegador.</Text>
      </View>
      {renderResult()}
      <TextField
        label="Correo" labelId="recuperacionCorreoLabel" value={correo}
        onChangeText={value => { setCorreo(value); setResult(null); }}
        error={result?.outcome === 'validation' ? result.message : undefined}
        keyboardType="email-address" autoCapitalize="none" autoCorrect={false}
        autoComplete="off" textContentType="none" disabled={busy}
        returnKeyType="send" onSubmitEditing={() => { void submit(); }}
      />
      <Button label={busy ? 'Enviando…' : 'Enviar enlace'} loading={busy} onPress={() => { void submit(); }} />
      <Button label="Volver al ingreso" variant="secondary" disabled={busy} onPress={onCancel} />
    </View>
  );
}
