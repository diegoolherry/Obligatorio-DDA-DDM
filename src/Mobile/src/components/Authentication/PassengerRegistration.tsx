import { useEffect, useRef, useState } from 'react';
import { Keyboard, Text, View } from 'react-native';
import type { TextInputInstance } from 'react-native';
import { Banner } from '../ui/Banner';
import { Button } from '../ui/Button';
import { TextField } from '../ui/TextField';
import { validateRegistration } from '../../services/Authentication/AuthenticationService';
import type { IAuthenticationService } from '../../services/Authentication/IAuthenticationService';
import type { AuthenticationResult } from '../../contracts/session';

const retryable = ['network', 'server', 'invalidResponse', 'cancelled'];

/** "Crear cuenta" mode of the ingreso tab. It never stores a session; on success it hands the email back to the login. */
export function PassengerRegistration({ service, initialCorreo = '', onRegistered, onCancel }: {
  service: IAuthenticationService;
  initialCorreo?: string;
  /** Called with the email that was registered so the login can prefill it. */
  onRegistered: (correo: string) => void;
  onCancel: () => void;
}) {
  const [nombre, setNombre] = useState('');
  const [correo, setCorreo] = useState(initialCorreo);
  const [contrasena, setContrasena] = useState('');
  const [busy, setBusy] = useState(false);
  const [fieldErrors, setFieldErrors] = useState<{ nombre?: string; correo?: string; contrasena?: string }>({});
  const [failure, setFailure] = useState<AuthenticationResult | null>(null);
  const mounted = useRef(false);
  const submitting = useRef(false);
  const emailInput = useRef<TextInputInstance>(null);
  const passwordInput = useRef<TextInputInstance>(null);

  useEffect(() => {
    mounted.current = true;
    return () => {
      mounted.current = false;
    };
  }, []);

  function clientErrors(messages: string[]) {
    const next: { nombre?: string; correo?: string; contrasena?: string } = {};
    for (const message of messages) {
      const key = message.startsWith('El nombre') ? 'nombre' : message.startsWith('El correo') ? 'correo' : 'contrasena';
      next[key] = next[key] ? `${next[key]} ${message}` : message;
    }
    return next;
  }

  function clearFeedback() {
    setFieldErrors({});
    setFailure(null);
  }

  async function submit() {
    if (submitting.current) return;
    const request = { nombre, correo, contrasena };
    const messages = validateRegistration(request);
    if (messages.length) {
      setFieldErrors(clientErrors(messages));
      setFailure(null);
      return;
    }
    submitting.current = true;
    setBusy(true);
    clearFeedback();
    Keyboard.dismiss();
    try {
      const result = await service.register(request);
      if (!mounted.current) return;
      setContrasena('');
      if (result.outcome === 'success') {
        onRegistered(request.correo);
        return;
      }
      if (result.outcome === 'conflict') setFieldErrors({ correo: result.message });
      else if (result.outcome === 'validation') setFieldErrors(clientErrors(result.message.split(/(?<=\.) /)));
      else setFailure(result);
    } finally {
      submitting.current = false;
      if (mounted.current) setBusy(false);
    }
  }

  function retry() {
    if (contrasena.length >= 8) void submit();
    else passwordInput.current?.focus();
  }

  return (
    <View className="gap-2">
      <View className="gap-1">
        <Text className="text-3xl font-bold text-ink-900" accessibilityRole="header">Crear cuenta</Text>
        <Text className="text-base text-ink-500">Registrate como pasajero con tu nombre, correo y una contraseña de 8 caracteres o más.</Text>
      </View>
      {failure !== null && (
        <Banner
          kind={failure.outcome === 'configuration' ? 'warning' : 'error'}
          actionLabel={retryable.includes(failure.outcome) ? 'Reintentar' : undefined}
          onAction={retryable.includes(failure.outcome) ? retry : undefined}
        >{failure.message}</Banner>
      )}
      <TextField
        label="Nombre" labelId="registroNombreLabel" value={nombre}
        onChangeText={value => { setNombre(value); clearFeedback(); }}
        error={fieldErrors.nombre} autoCapitalize="words" autoCorrect={false}
        autoComplete="off" textContentType="none" disabled={busy}
        returnKeyType="next" onSubmitEditing={() => emailInput.current?.focus()}
      />
      <TextField
        ref={emailInput} label="Correo" labelId="registroCorreoLabel" value={correo}
        onChangeText={value => { setCorreo(value); clearFeedback(); }}
        error={fieldErrors.correo} keyboardType="email-address" autoCapitalize="none" autoCorrect={false}
        autoComplete="off" textContentType="none" disabled={busy}
        returnKeyType="next" onSubmitEditing={() => passwordInput.current?.focus()}
      />
      <TextField
        ref={passwordInput} label="Contraseña" labelId="registroPasswordLabel" value={contrasena}
        onChangeText={value => { setContrasena(value); clearFeedback(); }}
        error={fieldErrors.contrasena} helperText="Entre 8 y 255 caracteres."
        secureTextEntry autoCapitalize="none" autoCorrect={false}
        autoComplete="off" textContentType="none" disabled={busy}
        returnKeyType="go" onSubmitEditing={() => { void submit(); }}
      />
      <Button label={busy ? 'Creando cuenta…' : 'Crear cuenta'} loading={busy} onPress={() => { void submit(); }} />
      <Button label="Ya tengo cuenta" variant="secondary" disabled={busy} onPress={onCancel} />
    </View>
  );
}
